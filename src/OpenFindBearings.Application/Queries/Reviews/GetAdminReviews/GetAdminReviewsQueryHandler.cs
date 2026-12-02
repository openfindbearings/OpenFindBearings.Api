using MediatR;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetAdminReviews
{
    /// <summary>
    /// 管理端评价列表处理器（v1.0.1）：批量补商家名与评价人昵称，便于识别虚假评价。
    /// </summary>
    public class GetAdminReviewsQueryHandler : IRequestHandler<GetAdminReviewsQuery, (List<TradeReviewDto> Items, int Total)>
    {
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IMerchantRepository _merchantRepository;
        private readonly IUserRepository _userRepository;

        /// <summary>注入评价、商家、用户仓储</summary>
        public GetAdminReviewsQueryHandler(
            ITradeReviewRepository reviewRepository,
            IMerchantRepository merchantRepository,
            IUserRepository userRepository)
        {
            _reviewRepository = reviewRepository;
            _merchantRepository = merchantRepository;
            _userRepository = userRepository;
        }

        /// <summary>执行查询并补商家名与评价人昵称</summary>
        public async Task<(List<TradeReviewDto> Items, int Total)> Handle(GetAdminReviewsQuery request, CancellationToken cancellationToken)
        {
            var (items, total) = await _reviewRepository.GetAdminPagedAsync(
                request.Status,
                request.MerchantId,
                request.Page < 1 ? 1 : request.Page,
                request.PageSize is < 1 or > 100 ? 20 : request.PageSize,
                cancellationToken);

            var merchantIds = items.Select(r => r.MerchantId).Distinct().ToList();
            var merchants = new Dictionary<Guid, string?>();
            if (merchantIds.Count > 0)
            {
                foreach (var merchant in await _merchantRepository.GetByIdsAsync(merchantIds, cancellationToken))
                    merchants[merchant.Id] = merchant.Name;
            }

            var userIds = items.Select(r => r.ReviewerUserId).Distinct().ToList();
            var names = new Dictionary<Guid, string>();
            if (userIds.Count > 0)
            {
                foreach (var user in await _userRepository.GetByIdsAsync(userIds, cancellationToken))
                    names[user.Id] = user.Nickname ?? string.Empty;
            }

            var dtos = items.Select(r =>
            {
                var dto = r.ToAdminDto(names.TryGetValue(r.ReviewerUserId, out var name) ? name : null);
                dto.MerchantName = merchants.TryGetValue(r.MerchantId, out var merchantName) ? merchantName : null;
                return dto;
            }).ToList();

            return (dtos, total);
        }
    }
}