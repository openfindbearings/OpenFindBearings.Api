using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Exceptions;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Application.Services.ContentModeration;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Domain.Services;

namespace OpenFindBearings.Application.Commands.Reviews.SubmitReview
{
    /// <summary>
    /// 提交评价处理器（v1.0.1）。
    /// 校验顺序：总开关 -> 违规暂停 -> 参数合法性 -> 寻货单归属 -> 谈成回执 -> 未评过 -> 窗口期 -> 内容机审。
    /// 内容审核结论决定落库状态：高危拒绝（记录违规）、中低危待审、正常按审核模式发布或待审。
    /// </summary>
    public class SubmitReviewCommandHandler : IRequestHandler<SubmitReviewCommand, SubmitReviewResult>
    {
        private readonly ISourcingDemandRepository _demandRepository;
        private readonly ISourcingResponseRepository _responseRepository;
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IReviewViolationRepository _violationRepository;
        private readonly IContentModerator _moderator;
        private readonly ReviewSettings _settings;
        private readonly IMerchantMemberRepository _memberRepository;
        private readonly INotificationService _notificationService;
        // 改动说明（2026-12-12 主业务门控）：评价要求账号已绑定手机号，需读业务用户资料
        private readonly IUserRepository _userRepository;
        private readonly ILogger<SubmitReviewCommandHandler> _logger;

        /// <summary>注入所需仓储、审核器与参数读取器</summary>
        public SubmitReviewCommandHandler(
            ISourcingDemandRepository demandRepository,
            ISourcingResponseRepository responseRepository,
            ITradeReviewRepository reviewRepository,
            IReviewViolationRepository violationRepository,
            IContentModerator moderator,
            ReviewSettings settings,
            IMerchantMemberRepository memberRepository,
            INotificationService notificationService,
            IUserRepository userRepository,
            ILogger<SubmitReviewCommandHandler> logger)
        {
            _demandRepository = demandRepository;
            _responseRepository = responseRepository;
            _reviewRepository = reviewRepository;
            _violationRepository = violationRepository;
            _moderator = moderator;
            _settings = settings;
            _memberRepository = memberRepository;
            _notificationService = notificationService;
            _userRepository = userRepository;
            _logger = logger;
        }

        /// <summary>执行提交评价</summary>
        public async Task<SubmitReviewResult> Handle(SubmitReviewCommand request, CancellationToken cancellationToken)
        {
            var options = await _settings.GetAsync(cancellationToken);
            if (!options.Enabled)
            {
                throw new InvalidOperationException("评价功能暂未开放");
            }

            // 改动说明（2026-12-12 主业务门控）：评价属于主业务，要求账号已绑定手机号，
            //   保证每条评价都能追溯到真实可联系的账号
            var reviewerUser = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
            if (reviewerUser != null && string.IsNullOrWhiteSpace(reviewerUser.Mobile))
            {
                throw new PhoneRequiredException("提交评价需要先绑定手机号");
            }

            // 改动说明（v1.0.1）：L1 高危词累计达阈值时暂停评价能力；
            // 滚动窗口 = ViolationSuspendDays，阈值命中即拒绝（窗口滑出后自动恢复）
            if (options.ViolationScoreThreshold > 0)
            {
                var since = DateTime.UtcNow.AddDays(-Math.Max(1, options.ViolationSuspendDays));
                var violationCount = await _violationRepository.CountSinceAsync(request.UserId, since, cancellationToken);
                if (violationCount >= options.ViolationScoreThreshold)
                {
                    _logger.LogWarning("评价能力已暂停: UserId={UserId} Count={Count}", request.UserId, violationCount);
                    return new SubmitReviewResult(null, "rejected",
                        $"因近期多次提交违规内容，评价功能已暂停 {options.ViolationSuspendDays} 天");
                }
            }

            // 评分与标签合法性
            if (request.Rating is < 1 or > 5)
            {
                throw new InvalidOperationException("评分必须为 1~5 星");
            }

            var tags = (request.Tags ?? new List<string>())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .Distinct()
                .ToList();
            if (tags.Count > ReviewTags.MaxTagsPerReview)
            {
                throw new InvalidOperationException($"最多选择 {ReviewTags.MaxTagsPerReview} 个标签");
            }
            if (tags.Any(t => !ReviewTags.All.Contains(t)))
            {
                throw new InvalidOperationException("包含不支持的标签");
            }

            // 寻货单归属与成交状态
            var demand = await _demandRepository.GetByIdAsync(request.DemandId, cancellationToken)
                ?? throw new InvalidOperationException("寻货单不存在");
            if (demand.PublisherUserId != request.UserId)
            {
                throw new UnauthorizedAccessException("只能评价自己发布的寻货单");
            }

            var responses = await _responseRepository.GetByDemandAsync(request.DemandId, cancellationToken);
            var selected = responses.FirstOrDefault(r => r.Id == demand.SelectedResponseId);

            // 改动说明（v1.0.1）：必须"谈成"才能评价——任意回执（没货/加价/拖延/其他）都会写 FeedbackAt，
            // 原实现只判 FeedbackAt 非空，导致没成交也能给差评
            if (selected is null || selected.FeedbackOutcome != SourcingDealOutcome.Confirmed)
            {
                throw new InvalidOperationException("该寻货单尚未确认成交，暂不能评价");
            }

            // 一单一评
            var existing = await _reviewRepository.GetByDemandAsync(request.DemandId, ReviewDirection.BuyerToMerchant, cancellationToken);
            if (existing is not null)
            {
                throw new InvalidOperationException("该寻货单已评价过");
            }

            // 窗口期：以首次谈成时刻为准，重复提交回执不会刷新
            var anchor = selected.ConfirmedAt ?? selected.FeedbackAt;
            if (anchor is null)
            {
                throw new InvalidOperationException("该寻货单尚未确认成交，暂不能评价");
            }
            var deadline = anchor.Value.AddDays(options.WindowDays);
            if (DateTime.UtcNow > deadline)
            {
                throw new InvalidOperationException($"已超过评价期限（成交后 {options.WindowDays} 天内）");
            }

            // 正文长度
            var content = string.IsNullOrWhiteSpace(request.Content) ? null : request.Content.Trim();
            if (content is not null && content.Length > options.MaxContentLength)
            {
                throw new InvalidOperationException($"评价内容不能超过 {options.MaxContentLength} 字");
            }

            // 内容机审
            var outcome = await _moderator.CheckAsync(content, cancellationToken);
            if (outcome.Rejected)
            {
                // 改动说明（v1.0.1）：先记录违规再正常返回拒绝，工作单元提交后违规留痕不会随异常回滚
                await _violationRepository.AddAsync(
                    new ReviewViolation(request.UserId, outcome.HitRule), cancellationToken);
                _logger.LogWarning("评价提交被高危词拦截: UserId={UserId} Rule={Rule}", request.UserId, outcome.HitRule);
                return new SubmitReviewResult(null, "rejected", "内容不符合社区规范，请修改后重新提交");
            }

            // 状态判定：命中中低危或 manual 模式一律待审
            var status = outcome.HitLevel is null && options.ModerationMode != "manual"
                ? ReviewStatus.Published
                : ReviewStatus.Pending;

            var review = new TradeReview(
                request.DemandId,
                ReviewDirection.BuyerToMerchant,
                selected.MerchantId,
                request.UserId,
                request.Rating,
                tags,
                outcome.SanitizedContent.Length == 0 ? null : outcome.SanitizedContent,
                request.IsAnonymous && options.AllowAnonymous,
                status,
                options.ModerationMode,
                outcome.HitRule,
                outcome.MaskedFields);

            await _reviewRepository.AddAsync(review, cancellationToken);

            _logger.LogInformation(
                "评价已提交: ReviewId={ReviewId} DemandId={DemandId} MerchantId={MerchantId} Status={Status}",
                review.Id, request.DemandId, selected.MerchantId, status);

            // 发布后通知商户管理员收到新评价（待审不通知，避免误报）
            if (status == ReviewStatus.Published)
            {
                var admins = await _memberRepository.GetActiveByMerchantAsync(selected.MerchantId, cancellationToken);
                foreach (var admin in admins.Where(m => m.Role == MerchantMember.RoleMerchantAdmin))
                {
                    await _notificationService.AddInAppAsync(
                        admin.UserId,
                        Notification.TypeReviewReceived,
                        "收到新评价",
                        request.IsAnonymous
                            ? $"你的商家收到一条 {request.Rating} 星匿名评价，可到「我的评价」查看并回复。"
                            : $"你的商家收到一条 {request.Rating} 星评价，可到「我的评价」查看并回复。",
                        bizType: "review",
                        bizId: review.Id,
                        cancellationToken: cancellationToken);
                }
            }

            return new SubmitReviewResult(review.Id, status == ReviewStatus.Published ? "published" : "pending");
        }
    }
}