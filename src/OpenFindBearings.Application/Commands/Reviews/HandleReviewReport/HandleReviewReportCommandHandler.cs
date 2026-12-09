using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Reviews.HandleReviewReport
{
    /// <summary>
    /// 处理举报处理器（v1.0.0）：举报成立时隐藏被举报评价并记录处理人。
    /// </summary>
    public class HandleReviewReportCommandHandler : IRequestHandler<HandleReviewReportCommand>
    {
        private readonly IReviewReportRepository _reportRepository;
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly INotificationService _notifications;
        private readonly ILogger<HandleReviewReportCommandHandler> _logger;

        /// <summary>注入举报、评价仓储、站内信服务与日志</summary>
        public HandleReviewReportCommandHandler(
            IReviewReportRepository reportRepository,
            ITradeReviewRepository reviewRepository,
            INotificationService notifications,
            ILogger<HandleReviewReportCommandHandler> logger)
        {
            _reportRepository = reportRepository;
            _reviewRepository = reviewRepository;
            _notifications = notifications;
            _logger = logger;
        }

        /// <summary>执行处理</summary>
        public async Task Handle(HandleReviewReportCommand request, CancellationToken cancellationToken)
        {
            var report = await _reportRepository.GetByIdAsync(request.ReportId, cancellationToken)
                ?? throw new InvalidOperationException("举报不存在");
            if (report.Status != ReviewReportStatus.Pending)
            {
                throw new InvalidOperationException("该举报已处理过");
            }

            report.Handle(request.Upheld, request.OperatorId);
            await _reportRepository.UpdateAsync(report, cancellationToken);

            if (request.Upheld)
            {
                var review = await _reviewRepository.GetByIdAsync(report.ReviewId, cancellationToken);
                if (review is not null && review.Status == ReviewStatus.Published)
                {
                    // 改动说明（2026-12-09 G7 连带）：Hide 现要求处置原因，举报成立自动隐藏写明来源
                    review.Hide("举报成立，平台自动隐藏");
                    await _reviewRepository.UpdateAsync(review, cancellationToken);
                }
            }

            // 改动说明（v1.0.1）：举报处理结果通知举报人（设计 3.7 要求）
            await _notifications.AddInAppAsync(
                report.ReporterUserId,
                Notification.TypeReviewReportHandled,
                request.Upheld ? "举报已成立" : "举报已处理",
                request.Upheld
                    ? "你举报的评价经核查成立，已从公开展示中移除。"
                    : "经核查，你举报的评价未违反社区规范，暂不下架。",
                Notification.BizReview,
                report.ReviewId,
                cancellationToken);

            _logger.LogInformation("举报已处理: ReportId={ReportId} Upheld={Upheld}", report.Id, request.Upheld);
        }
    }
}
