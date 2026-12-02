using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Application.Services.ContentModeration;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Domain.Services;

namespace OpenFindBearings.Application.Commands.Reviews.SubmitReview
{
    /// <summary>
    /// 提交评价处理器（v1.0.0 评价系统）。
    /// 校验顺序：总开关 -> 寻货单归属 -> 已有成交回执 -> 未评过 -> 窗口期 -> 参数合法性 -> 内容机审。
    /// 内容审核结论决定落库状态：高危拒绝、中低危待审、正常按审核模式发布或待审。
    /// </summary>
    public class SubmitReviewCommandHandler : IRequestHandler<SubmitReviewCommand, SubmitReviewResult>
    {
        private readonly ISourcingDemandRepository _demandRepository;
        private readonly ISourcingResponseRepository _responseRepository;
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IMerchantRepository _merchantRepository;
        private readonly IContentModerator _moderator;
        private readonly ReviewSettings _settings;
        private readonly ILogger<SubmitReviewCommandHandler> _logger;

        /// <summary>注入所需仓储、审核器与参数读取器</summary>
        public SubmitReviewCommandHandler(
            ISourcingDemandRepository demandRepository,
            ISourcingResponseRepository responseRepository,
            ITradeReviewRepository reviewRepository,
            IMerchantRepository merchantRepository,
            IContentModerator moderator,
            ReviewSettings settings,
            ILogger<SubmitReviewCommandHandler> logger)
        {
            _demandRepository = demandRepository;
            _responseRepository = responseRepository;
            _reviewRepository = reviewRepository;
            _merchantRepository = merchantRepository;
            _moderator = moderator;
            _settings = settings;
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
            if (selected is null || selected.FeedbackAt is null)
            {
                throw new InvalidOperationException("该寻货单尚未完成成交，暂不能评价");
            }

            // 一单一评
            var existing = await _reviewRepository.GetByDemandAsync(request.DemandId, ReviewDirection.BuyerToMerchant, cancellationToken);
            if (existing is not null)
            {
                throw new InvalidOperationException("该寻货单已评价过");
            }

            // 窗口期
            var deadline = selected.FeedbackAt.Value.AddDays(options.WindowDays);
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
                _logger.LogWarning("评价提交被高危词拦截: UserId={UserId} Rule={Rule}", request.UserId, outcome.HitRule);
                throw new InvalidOperationException("内容不符合社区规范，请修改后重新提交");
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

            return new SubmitReviewResult(review.Id, status == ReviewStatus.Published ? "published" : "pending");
        }
    }
}