using MediatR;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetMerchantReviews
{
    /// <summary>
    /// 商家评价列表处理器（v1.0.0）：只返回 Published，匿名评价不暴露评价人。
    /// </summary>
    public class GetMerchantReviewsQueryHandler : IRequestHandler<GetMerchantReviewsQuery, (List<TradeReviewDto> Items, int Total)>
    {
        private readonly ITradeReviewRepository _reviewRepository;

        /// <summary>注入评价仓储</summary>
        public GetMerchantReviewsQueryHandler(ITradeReviewRepository reviewRepository) => _reviewRepository = reviewRepository;

        /// <summary>执行查询</summary>
        public async Task<(List<TradeReviewDto> Items, int Total)> Handle(GetMerchantReviewsQuery request, CancellationToken cancellationToken)
        {
            var (items, total) = await _reviewRepository.GetPublishedPagedAsync(
                request.MerchantId,
                request.Page < 1 ? 1 : request.Page,
                request.PageSize is < 1 or > 100 ? 20 : request.PageSize,
                cancellationToken);

            var dtos = items.Select(r => r.ToPublicDto()).ToList();
            return (dtos, total);
        }
    }
}
