using MediatR;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetMyPendingReviews
{
    /// <summary>
    /// 待评价查询处理器（v1.0.1）：遍历本人已关闭的寻货单，筛出"谈成且未评价、仍在窗口内"的成交。
    /// 改动说明：只认 Confirmed 回执——没谈成（无货/加价/拖延/其他）不算可评价的成交；
    /// 窗口锚点改为首次谈成时刻 ConfirmedAt，重复提交回执不会续期。
    /// 单人寻货单量级在几十条以内，逐单判断可读性优先；数据量上来后可下推为单条 SQL。
    /// </summary>
    public class GetMyPendingReviewsQueryHandler : IRequestHandler<GetMyPendingReviewsQuery, List<PendingReviewDto>>
    {
        private readonly ISourcingDemandRepository _demandRepository;
        private readonly ISourcingResponseRepository _responseRepository;
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly IMerchantRepository _merchantRepository;
        private readonly ReviewSettings _settings;

        /// <summary>注入寻货、应答、评价、商家仓储与参数读取器</summary>
        public GetMyPendingReviewsQueryHandler(
            ISourcingDemandRepository demandRepository,
            ISourcingResponseRepository responseRepository,
            ITradeReviewRepository reviewRepository,
            IMerchantRepository merchantRepository,
            ReviewSettings settings)
        {
            _demandRepository = demandRepository;
            _responseRepository = responseRepository;
            _reviewRepository = reviewRepository;
            _merchantRepository = merchantRepository;
            _settings = settings;
        }

        /// <summary>执行查询</summary>
        public async Task<List<PendingReviewDto>> Handle(GetMyPendingReviewsQuery request, CancellationToken cancellationToken)
        {
            var options = await _settings.GetAsync(cancellationToken);
            if (!options.Enabled) return new List<PendingReviewDto>();

            var demands = await _demandRepository.GetByPublisherAsync(request.UserId, cancellationToken);
            var result = new List<PendingReviewDto>();

            foreach (var demand in demands.Where(d => d.SelectedResponseId.HasValue))
            {
                var reviewed = await _reviewRepository.GetByDemandAsync(demand.Id, ReviewDirection.BuyerToMerchant, cancellationToken);
                if (reviewed is not null) continue;

                var responses = await _responseRepository.GetByDemandAsync(demand.Id, cancellationToken);
                var selected = responses.FirstOrDefault(r => r.Id == demand.SelectedResponseId);
                if (selected?.FeedbackOutcome != SourcingDealOutcome.Confirmed) continue;

                var anchor = selected.ConfirmedAt ?? selected.FeedbackAt;
                if (anchor is null) continue;

                var deadline = anchor.Value.AddDays(options.WindowDays);
                var daysLeft = (int)Math.Floor((deadline - DateTime.UtcNow).TotalDays);
                if (daysLeft < 0) continue;

                var merchant = await _merchantRepository.GetByIdAsync(selected.MerchantId, cancellationToken);
                result.Add(new PendingReviewDto
                {
                    DemandId = demand.Id,
                    PartNumber = demand.PartNumber,
                    Brand = demand.Brand,
                    MerchantId = selected.MerchantId,
                    MerchantName = merchant?.Name,
                    FeedbackAt = anchor,
                    DaysLeft = daysLeft
                });
            }

            return result.OrderByDescending(r => r.FeedbackAt).ToList();
        }
    }
}