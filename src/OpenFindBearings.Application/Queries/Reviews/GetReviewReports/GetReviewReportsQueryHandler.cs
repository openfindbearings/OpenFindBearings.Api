using MediatR;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetReviewReports
{
    /// <summary>
    /// 举报队列处理器（v1.0.1）：批量取被举报评价并给正文摘要，避免逐条查询的 N+1。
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

            var reviewIds = items.Select(r => r.ReviewId).Distinct().ToList();
            var reviews = new Dictionary<Guid, Domain.Entities.TradeReview>();
            if (reviewIds.Count > 0)
            {
                foreach (var review in await _reviewRepository.GetByIdsAsync(reviewIds, cancellationToken))
                    reviews[review.Id] = review;
            }

            var dtos = items.Select(report =>
            {
                reviews.TryGetValue(report.ReviewId, out var review);
                return new ReviewReportDto
                {
                    Id = report.Id,
                    ReviewId = report.ReviewId,
                    // 管理端列表只给摘要，避免长正文撑破表格
                    ReviewContent = review?.Content is { Length: > 100 } content
                        ? content[..100] + "…"
                        : review?.Content,
                    ReviewStatus = review is null ? 0 : (int)review.Status,
                    ReporterUserId = report.ReporterUserId,
                    ReasonType = (int)report.ReasonType,
                    Reason = report.Reason,
                    Status = (int)report.Status,
                    HandledAt = report.HandledAt,
                    CreatedAt = report.CreatedAt
                };
            }).ToList();

            return (dtos, total);
        }
    }
}