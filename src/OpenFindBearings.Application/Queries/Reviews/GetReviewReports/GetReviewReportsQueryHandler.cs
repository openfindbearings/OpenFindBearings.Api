using MediatR;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetReviewReports
{
    /// <summary>
    /// 举报队列处理器（v1.0.0）：附带被举报评价的正文摘要与当前状态。
    /// </summary>
    public class GetReviewReportsQueryHandler : IRequestHandler<GetReviewReportsQuery, (List<ReviewReportDto> Items, int Total)>
    {
        private readonly IReviewReportRepository _reportRepository;
        private readonly ITradeReviewRepository _reviewRepository;

        /// <summary>注入举报与评价仓储</summary>
        public GetReviewReportsQueryHandler(IReviewReportRepository reportRepository, ITradeReviewRepository reviewRepository)
        {
            _reportRepository = reportRepository;
            _reviewRepository = reviewRepository;
        }

        /// <summary>执行查询</summary>
        public async Task<(List<ReviewReportDto> Items, int Total)> Handle(GetReviewReportsQuery request, CancellationToken cancellationToken)
        {
            var (items, total) = await _reportRepository.GetPagedAsync(
                request.Status,
                request.Page < 1 ? 1 : request.Page,
                request.PageSize is < 1 or > 100 ? 20 : request.PageSize,
                cancellationToken);

            var dtos = new List<ReviewReportDto>();
            foreach (var report in items)
            {
                var review = await _reviewRepository.GetByIdAsync(report.ReviewId, cancellationToken);
                dtos.Add(new ReviewReportDto
                {
                    Id = report.Id,
                    ReviewId = report.ReviewId,
                    ReviewContent = review?.Content,
                    ReviewStatus = review is null ? 0 : (int)review.Status,
                    ReporterUserId = report.ReporterUserId,
                    ReasonType = (int)report.ReasonType,
                    Reason = report.Reason,
                    Status = (int)report.Status,
                    HandledAt = report.HandledAt,
                    CreatedAt = report.CreatedAt
                });
            }

            return (dtos, total);
        }
    }
}
