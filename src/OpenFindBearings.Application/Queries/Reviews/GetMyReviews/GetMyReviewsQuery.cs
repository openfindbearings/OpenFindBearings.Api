using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Application.DTOs;

namespace OpenFindBearings.Application.Queries.Reviews.GetMyReviews
{
    /// <summary>
    /// 我提交的评价（v1.0.0 评价系统）：含待审与驳回，用于查看审核进度与原因。
    /// </summary>
    public record GetMyReviewsQuery(Guid UserId, int Page = 1, int PageSize = 20)
        : IRequest<(List<TradeReviewDto> Items, int Total)>, IQuery;
}
