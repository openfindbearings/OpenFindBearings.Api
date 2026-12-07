using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Reviews.ReportReview
{
    /// <summary>
    /// 举报处理器（v1.0.0）：校验评价存在且已发布、非本人所发、未重复举报；
    /// 举报数达阈值时把评价自动转待审，进人工复核队列。
    /// </summary>
    public class ReportReviewCommandHandler : IRequestHandler<ReportReviewCommand>
    {
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IReviewReportRepository _reportRepository;
        private readonly ReviewSettings _settings;
        private readonly INotificationService _notificationService;
        private readonly ILogger<ReportReviewCommandHandler> _logger;

        /// <summary>注入评价、举报仓储、参数读取器与通知服务</summary>
        public ReportReviewCommandHandler(
            ITradeReviewRepository reviewRepository,
            IReviewReportRepository reportRepository,
            ReviewSettings settings,
            INotificationService notificationService,
            ILogger<ReportReviewCommandHandler> logger)
        {
            _reviewRepository = reviewRepository;
            _reportRepository = reportRepository;
            _settings = settings;
            _notificationService = notificationService;
            _logger = logger;
        }

        /// <summary>执行举报</summary>
        public async Task Handle(ReportReviewCommand request, CancellationToken cancellationToken)
        {
            var options = await _settings.GetAsync(cancellationToken);
            if (!options.Enabled) throw new InvalidOperationException("评价功能暂未开放");

            // 改动说明（v1.0.1）：端点是 int 强转枚举、说明列 varchar(200)，必须在此校验，
            // 否则非法枚举值可入库、超长说明会让存库直接 500
            if (!Enum.IsDefined(request.ReasonType))
                throw new InvalidOperationException("举报类型不合法");
            var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
            if (reason is not null && reason.Length > 200)
                throw new InvalidOperationException("补充说明不能超过 200 字");

            var review = await _reviewRepository.GetByIdAsync(request.ReviewId, cancellationToken)
                ?? throw new InvalidOperationException("评价不存在");

            if (review.Status != ReviewStatus.Published)
            {
                throw new InvalidOperationException("该评价当前不在公开展示中");
            }
            if (review.ReviewerUserId == request.UserId)
            {
                throw new InvalidOperationException("不能举报自己提交的评价");
            }
            if (await _reportRepository.ExistsAsync(request.ReviewId, request.UserId, cancellationToken))
            {
                throw new InvalidOperationException("你已举报过该评价");
            }

            var report = new ReviewReport(request.ReviewId, request.UserId, request.ReasonType, reason);
            await _reportRepository.AddAsync(report, cancellationToken);

            // 达阈值自动转待审，等待人工复核
            var pendingCount = await _reportRepository.CountPendingAsync(request.ReviewId, cancellationToken) + 1;
            if (pendingCount >= options.ReportHideThreshold)
            {
                review.SendToPending("举报达阈值自动转待审");
                await _reviewRepository.UpdateAsync(review, cancellationToken);
                _logger.LogWarning("评价因举报达阈值转待审: ReviewId={ReviewId} Count={Count}", review.Id, pendingCount);
            }

            // 新举报通知管理员（运营及时处置；失败不阻断举报本身）
            await _notificationService.SendToAdminsAsync(
                "评价被举报",
                $"商家 {review.MerchantId} 的评价（{review.Rating} 星）收到新举报，请到评价管理处理。",
                cancellationToken);
        }
    }
}
