using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Application.Queries.Reviews.GetAdminReviews
{
    /// <summary>
    /// 管理端评价列表（v1.0.0 评价系统）：默认按待审队列取。
    /// </summary>
    public record GetAdminReviewsQuery(ReviewStatus? Status, Guid? MerchantId, int Page = 1, int PageSize = 20)
        : IRequest<(List<TradeReviewDto> Items, int Total)>, IQuery;
}
