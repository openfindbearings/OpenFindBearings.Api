using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Application.Queries.Reviews.GetReviewReports
{
    /// <summary>
    /// 举报队列（v1.0.0 评价系统，管理端）
    /// </summary>
    public record GetReviewReportsQuery(ReviewReportStatus? Status, int Page = 1, int PageSize = 20)
        : IRequest<(List<ReviewReportDto> Items, int Total)>, IQuery;
}
