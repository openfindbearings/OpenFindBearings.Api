using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Reviews.ModerateReview
{
    /// <summary>
    /// 评价处置处理器（v1.0.0）：按动作驱动实体状态流转，动作非法组合直接拒绝。
    /// </summary>
    public class ModerateReviewCommandHandler : IRequestHandler<ModerateReviewCommand>
    {
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly ILogger<ModerateReviewCommandHandler> _logger;

        /// <summary>注入评价仓储与日志</summary>
        public ModerateReviewCommandHandler(ITradeReviewRepository reviewRepository, ILogger<ModerateReviewCommandHandler> logger)
        {
            _reviewRepository = reviewRepository;
            _logger = logger;
        }

        /// <summary>执行处置</summary>
        public async Task Handle(ModerateReviewCommand request, CancellationToken cancellationToken)
        {
            var review = await _reviewRepository.GetByIdAsync(request.ReviewId, cancellationToken)
                ?? throw new InvalidOperationException("评价不存在");

            switch (request.Action)
            {
                case ModerateAction.Approve:
                    if (review.Status is ReviewStatus.Removed)
                        throw new InvalidOperationException("已删除的评价不能重新发布");
                    review.Approve();
                    break;

                case ModerateAction.Reject:
                    if (string.IsNullOrWhiteSpace(request.Reason))
                        throw new InvalidOperationException("驳回必须填写原因");
                    review.Reject(request.Reason.Trim());
                    break;

                case ModerateAction.Hide:
                    if (review.Status != ReviewStatus.Published)
                        throw new InvalidOperationException("只有已发布的评价可以隐藏");
                    review.Hide();
                    break;

                case ModerateAction.Remove:
                    review.Remove();
                    break;

                default:
                    throw new InvalidOperationException("不支持的处置动作");
            }

            await _reviewRepository.UpdateAsync(review, cancellationToken);
            _logger.LogInformation("评价处置完成: ReviewId={ReviewId} Action={Action}", review.Id, request.Action);
        }
    }
}
