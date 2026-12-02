using MediatR;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetMyReviews
{
    /// <summary>
    /// 我提交的评价处理器（v1.0.1）：本人可见全部状态与驳回原因；总开关关闭时返回空列表。
    /// </summary>
    public class GetMyReviewsQueryHandler : IRequestHandler<GetMyReviewsQuery, (List<TradeReviewDto> Items, int Total)>
    {
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IMerchantRepository _merchantRepository;
        private readonly ReviewSettings _settings;

        /// <summary>注入评价、商家仓储与参数读取器</summary>
        public GetMyReviewsQueryHandler(
            ITradeReviewRepository reviewRepository,
            IMerchantRepository merchantRepository,
            ReviewSettings settings)
        {
            _reviewRepository = reviewRepository;
            _merchantRepository = merchantRepository;
            _settings = settings;
        }

        /// <summary>执行查询并补商家名</summary>
        public async Task<(List<TradeReviewDto> Items, int Total)> Handle(GetMyReviewsQuery request, CancellationToken cancellationToken)
        {
            var options = await _settings.GetAsync(cancellationToken);
            if (!options.Enabled)
                return (new List<TradeReviewDto>(), 0);

            var (items, total) = await _reviewRepository.GetByReviewerPagedAsync(
                request.UserId,
                request.Page < 1 ? 1 : request.Page,
                request.PageSize is < 1 or > 100 ? 20 : request.PageSize,
                cancellationToken);

            // 改动说明（v1.0.1）：一次批量取商家名，替代原先逐条查询的 N+1
            var merchantIds = items.Select(r => r.MerchantId).Distinct().ToList();
            var merchants = new Dictionary<Guid, string?>();
            if (merchantIds.Count > 0)
            {
                foreach (var merchant in await _merchantRepository.GetByIdsAsync(merchantIds, cancellationToken))
                    merchants[merchant.Id] = merchant.Name;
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