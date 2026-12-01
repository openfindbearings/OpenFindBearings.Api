using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Application.DTOs;

namespace OpenFindBearings.Application.Queries.Reviews.GetMerchantReviews
{
    /// <summary>
    /// 商家已发布评价列表（v1.0.0 评价系统）：公开可见，匿名脱敏。
    /// </summary>
    public record GetMerchantReviewsQuery(Guid MerchantId, int Page = 1, int PageSize = 20)
        : IRequest<(List<TradeReviewDto> Items, int Total)>, IQuery;
}
