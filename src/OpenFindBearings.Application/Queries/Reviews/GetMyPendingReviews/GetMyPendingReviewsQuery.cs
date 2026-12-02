using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Application.DTOs;

namespace OpenFindBearings.Application.Queries.Reviews.GetMyPendingReviews
{
    /// <summary>
    /// 我的待评价（v1.0.0 评价系统）：已成交、未评价、仍在窗口期内的寻货单。
    /// </summary>
    public record GetMyPendingReviewsQuery(Guid UserId) : IRequest<List<PendingReviewDto>>, IQuery;
}
