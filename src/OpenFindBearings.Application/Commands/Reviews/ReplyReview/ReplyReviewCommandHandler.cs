using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Reviews.ReplyReview
{
    /// <summary>
    /// 商家回复评价处理器：校验商户归属与操作人在职身份，写入回复并通知评价人。
    /// </summary>
    public class ReplyReviewCommandHandler : IRequestHandler<ReplyReviewCommand, ReplyReviewResult>
    {
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IMerchantMemberRepository _memberRepository;
        private readonly INotificationService _notificationService;
        private readonly ILogger<ReplyReviewCommandHandler> _logger;

        /// <summary>注入评价仓储、商户成员仓储、通知服务与日志</summary>
        public ReplyReviewCommandHandler(
            ITradeReviewRepository reviewRepository,
            IMerchantMemberRepository memberRepository,
            INotificationService notificationService,
            ILogger<ReplyReviewCommandHandler> logger)
        {
            _reviewRepository = reviewRepository;
            _memberRepository = memberRepository;
            _notificationService = notificationService;
            _logger = logger;
        }

        /// <summary>执行回复：归属校验 -> 在职成员校验 -> 写入回复 -> 通知评价人</summary>
        public async Task<ReplyReviewResult> Handle(ReplyReviewCommand request, CancellationToken cancellationToken)
        {
            var review = await _reviewRepository.GetByIdAsync(request.ReviewId, cancellationToken);
            if (review == null)
                throw new InvalidOperationException("评价不存在");

            // 只能回复本商户的评价，防止跨商户越权
            if (review.MerchantId != request.MerchantId)
                throw new InvalidOperationException("无权回复该评价");

            // 仅该商户在职成员可回复（管理员与普通成员均可，纠纷响应属日常客服动作）
            var member = await _memberRepository.GetActiveByUserAndMerchantAsync(
                request.UserId, request.MerchantId, cancellationToken);
            if (member == null)
                throw new InvalidOperationException("仅该商户在职成员可回复评价");

            review.ReplyByMerchant(request.Content);
            await _reviewRepository.UpdateAsync(review, cancellationToken);

            // 回复后通知评价人（失败不阻断回复本身，通知服务内部 best-effort）
            await _notificationService.AddInAppAsync(
                review.ReviewerUserId,
                Notification.TypeReviewReply,
                "商家回复了你的评价",
                $"你对「{review.Rating} 星」评价的回复：{review.MerchantReply}",
                bizType: "review",
                bizId: review.Id,
                cancellationToken: cancellationToken);

            _logger.LogInformation(
                "商家回复评价: ReviewId={ReviewId}, MerchantId={MerchantId}, UserId={UserId}",
                review.Id, request.MerchantId, request.UserId);

            return new ReplyReviewResult(review.Id, review.MerchantReply!, review.MerchantRepliedAt);
        }
    }
}