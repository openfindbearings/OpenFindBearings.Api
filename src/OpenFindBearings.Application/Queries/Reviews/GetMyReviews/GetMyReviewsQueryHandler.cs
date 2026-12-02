using MediatR;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetMyReviews
{
    /// <summary>
    /// 我提交的评价处理器（v1.0.0）：本人可见全部状态与驳回原因。
    /// </summary>
    public class GetMyReviewsQueryHandler : IRequestHandler<GetMyReviewsQuery, (List<TradeReviewDto> Items, int Total)>
    {
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IMerchantRepository _merchantRepository;

        /// <summary>注入评价与商家仓储</summary>
        public GetMyReviewsQueryHandler(ITradeReviewRepository reviewRepository, IMerchantRepository merchantRepository)
        {
            _reviewRepository = reviewRepository;
            _merchantRepository = merchantRepository;
        }

        /// <summary>执行查询并补商家名</summary>
        public async Task<(List<TradeReviewDto> Items, int Total)> Handle(GetMyReviewsQuery request, CancellationToken cancellationToken)
        {
            var (items, total) = await _reviewRepository.GetByReviewerPagedAsync(
                request.UserId,
                request.Page < 1 ? 1 : request.Page,
                request.PageSize is < 1 or > 100 ? 20 : request.PageSize,
                cancellationToken);

            var merchantIds = items.Select(r => r.MerchantId).Distinct().ToList();
            var merchants = new Dictionary<Guid, string?>();
            foreach (var id in merchantIds)
            {
                var merchant = await _merchantRepository.GetByIdAsync(id, cancellationToken);
                merchants[id] = merchant?.Name;
            }

            var dtos = items.Select(r =>
            {
                var dto = r.ToOwnerDto();
                dto.MerchantName = merchants.TryGetValue(r.MerchantId, out var name) ? name : null;
                return dto;
            }).ToList();

            return (dtos, total);
        }
    }
}
