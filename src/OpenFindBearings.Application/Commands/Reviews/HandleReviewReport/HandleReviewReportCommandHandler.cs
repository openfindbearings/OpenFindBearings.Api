using MediatR;
using Microsoft.Extensions.Logging;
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
        private readonly ILogger<HandleReviewReportCommandHandler> _logger;

        /// <summary>注入举报、评价仓储与日志</summary>
        public HandleReviewReportCommandHandler(
            IReviewReportRepository reportRepository,
            ITradeReviewRepository reviewRepository,
            ILogger<HandleReviewReportCommandHandler> logger)
        {
            _reportRepository = reportRepository;
            _reviewRepository = reviewRepository;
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
                    review.Hide();
                    await _reviewRepository.UpdateAsync(review, cancellationToken);
                }
            }

            _logger.LogInformation("举报已处理: ReportId={ReportId} Upheld={Upheld}", report.Id, request.Upheld);
        }
    }
}
