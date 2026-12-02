using MediatR;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetMerchantReviews
{
    /// <summary>
    /// 商家评价列表处理器（v1.0.1）：只返回 Published；匿名评价不暴露评价人，实名评价显示脱敏昵称。
    /// </summary>
    public class GetMerchantReviewsQueryHandler : IRequestHandler<GetMerchantReviewsQuery, (List<TradeReviewDto> Items, int Total)>
    {
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IUserRepository _userRepository;
        private readonly ReviewSettings _settings;

        /// <summary>注入评价、用户仓储与参数读取器</summary>
        public GetMerchantReviewsQueryHandler(
            ITradeReviewRepository reviewRepository,
            IUserRepository userRepository,
            ReviewSettings settings)
        {
            _reviewRepository = reviewRepository;
            _userRepository = userRepository;
            _settings = settings;
        }

        /// <summary>执行查询</summary>
        public async Task<(List<TradeReviewDto> Items, int Total)> Handle(GetMerchantReviewsQuery request, CancellationToken cancellationToken)
        {
            // 改动说明（v1.0.1）：总开关关闭时查询返回空列表（与"展示隐藏"口径一致，数据保留）
            var options = await _settings.GetAsync(cancellationToken);
            if (!options.Enabled)
                return (new List<TradeReviewDto>(), 0);

            var (items, total) = await _reviewRepository.GetPublishedPagedAsync(
                request.MerchantId,
                request.Page < 1 ? 1 : request.Page,
                request.PageSize is < 1 or > 100 ? 20 : request.PageSize,
                cancellationToken);

            // 批量取实名评价人的昵称，避免逐条查询
            var userIds = items.Where(r => !r.IsAnonymous).Select(r => r.ReviewerUserId).Distinct().ToList();
            var names = new Dictionary<Guid, string>();
            if (userIds.Count > 0)
            {
                var users = await _userRepository.GetByIdsAsync(userIds, cancellationToken);
                foreach (var user in users)
                    names[user.Id] = user.Nickname ?? string.Empty;
            }

            var dtos = items
                .Select(r => r.ToPublicDto(names.TryGetValue(r.ReviewerUserId, out var name) ? name : null))
                .ToList();
            return (dtos, total);
        }
    }
}