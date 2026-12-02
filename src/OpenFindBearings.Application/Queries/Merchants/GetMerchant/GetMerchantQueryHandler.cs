using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Application.Shared;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Application.Queries.Merchants.GetMerchant
{
    /// <summary>
    /// 获取商家查询处理器
    /// </summary>
    public class GetMerchantQueryHandler : IRequestHandler<GetMerchantQuery, MerchantDetailDto?>
    {
        private readonly IMerchantRepository _merchantRepository;
        private readonly IMerchantBearingRepository _merchantBearingRepository;
        // v2.6.0 商家主页：成员标记（成员区渲染依据）+ 集体任务达成数（勋章园卡通关史）
        private readonly IMerchantMemberRepository _memberRepository;
        private readonly IMerchantTaskRepository _taskRepository;
        // 2026-11-29 修复：MerchantDetailDto.IsFollowed 此前从未赋值（端点查了关注状态又注释掉赋值），
        // 详情页关注按钮永远显示"未关注"；关注状态在 handler 内一次查询直接落到 DTO
        private readonly IUserMerchantFollowRepository _followRepository;
        private readonly ITradeReviewRepository _reviewRepository;
        private readonly ReviewSettings _reviewSettings;
        // 改动说明（v1.0.1）：待评价数需要回看寻货单与成交应答
        private readonly ISourcingDemandRepository _demandRepository;
        private readonly ISourcingResponseRepository _responseRepository;
        private readonly ILogger<GetMerchantQueryHandler> _logger;

        public GetMerchantQueryHandler(
            IMerchantRepository merchantRepository,
            IMerchantBearingRepository merchantBearingRepository,
            IMerchantMemberRepository memberRepository,
            IMerchantTaskRepository taskRepository,
            IUserMerchantFollowRepository followRepository,
            // 改动说明（v1.0.0 评价系统）：商家详情展示评分摘要与高频标签
            ITradeReviewRepository reviewRepository,
            ReviewSettings reviewSettings,
            ISourcingDemandRepository demandRepository,
            ISourcingResponseRepository responseRepository,
            ILogger<GetMerchantQueryHandler> logger)
        {
            _merchantRepository = merchantRepository;
            _merchantBearingRepository = merchantBearingRepository;
            _memberRepository = memberRepository;
            _taskRepository = taskRepository;
            _followRepository = followRepository;
            _reviewRepository = reviewRepository;
            _reviewSettings = reviewSettings;
            _demandRepository = demandRepository;
            _responseRepository = responseRepository;
            _logger = logger;
        }

        public async Task<MerchantDetailDto?> Handle(GetMerchantQuery request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("获取商家详情: MerchantId={MerchantId}, IsAuthenticated={IsAuthenticated}",
                request.Id, request.IsAuthenticated);

            var merchant = await _merchantRepository.GetByIdAsync(request.Id, cancellationToken);
            if (merchant == null)
                return null;

            // 修复 B6：提名草稿（Draft）商户对 C 端不可见（资料未补全、未提交审核）
            if (merchant.Status == Domain.Enums.MerchantStatus.Draft)
                return null;

            // 获取商家在售产品列表
            var merchantBearings = await _merchantBearingRepository.GetOnSaleByMerchantAsync(request.Id, cancellationToken);

            var products = merchantBearings.Select(mb => mb.ToDto(request.IsAuthenticated)).ToList();

            var dto = merchant.ToDetailDto(products);

            // v2.6.0 商家主页：集体任务累计达成数（公开信任信号，所有访客可见）
            dto.CompletedTaskCount = await _taskRepository.CountCompletionsAsync(request.Id, cancellationToken);

            // 改动说明（v1.0.0 评价系统）：评分摘要与高频标签（不足最少样本数不下发平均分）
            var reviewOptions = await _reviewSettings.GetAsync(cancellationToken);
            // 改动说明（v1.0.1）：总开关关闭时评分与标签全部归零，与"入口隐藏、展示隐藏"口径一致
            if (reviewOptions.Enabled)
            {
                var (ratingCount, ratingAverage) = await _reviewRepository.GetRatingSummaryAsync(request.Id, cancellationToken);
                dto.RatingCount = ratingCount;
                dto.RatingAverage = ratingCount >= reviewOptions.MinCountForAverage ? ratingAverage : null;
                dto.TopTags = (await _reviewRepository.GetTopTagsAsync(request.Id, 3, cancellationToken))
                    .Select(t => t.Tag)
                    .ToList();
            }

            // 关注状态：仅登录用户查询（未登录恒 false）
            if (request.UserId.HasValue)
            {
                dto.IsFollowed = await _followRepository.ExistsAsync(request.UserId.Value, request.Id, cancellationToken);

                // 改动说明（v1.0.1）：下发当前用户在该商家的待评价数，详情页可直接引导去评价
                if (reviewOptions.Enabled)
                    dto.PendingReviewCount = await CountPendingReviewsAsync(
                        request.UserId.Value, request.Id, reviewOptions.WindowDays, cancellationToken);
            }

            // 成员标记：仅登录用户查一次在职成员关系（非成员/未登录保持 false）；
            // 角色数据管理页走 store currentMerchant（成员列表接口），详情 DTO 不冗余暴露（v2.6.0 双界面拆分）
            if (request.UserId.HasValue)
            {
                var membership = await _memberRepository.GetActiveByUserAndMerchantAsync(
                    request.UserId.Value, request.Id, cancellationToken);
                dto.IsMerchantMember = membership != null;
                // 改动说明（v1.6.0 电话单轨）：本商户在职成员查看自家商户时随详情下发联系方式
                //   （信息维护页预填用）；其他任何查看者恒为 null——号码只在寻货撮合达成后互给
                if (membership != null)
                {
                    dto.Contact = new MerchantContactDto
                    {
                        ContactPerson = merchant.Contact?.ContactPerson,
                        Phone = merchant.Contact?.Phone,
                        Mobile = merchant.Contact?.Mobile,
                        Email = merchant.Contact?.Email,
                        Address = merchant.Contact?.Address
                    };
                }
            }

            // 改动说明（v1.59.8 互联网数据公开口径）：互联网来源商家（无账号、未认证）的联系方式属公开抓取数据，
            //   对非成员查看者按"如实公布"口径下发——手机、固话、联系人、邮箱、地址全部原样，
            //   前端可直接拨打；认证商家与其他未认证商家仍保持 Contact=null（走寻货撮合互给）
            if (dto.Contact == null && dto.IsInternetSource)
            {
                dto.Contact = new MerchantContactDto
                {
                    ContactPerson = merchant.Contact?.ContactPerson,
                    Phone = merchant.Contact?.Phone,
                    Mobile = merchant.Contact?.Mobile,
                    Email = merchant.Contact?.Email,
                    Address = merchant.Contact?.Address
                };
            }
            return dto;
        }

        /// <summary>
        /// 统计当前用户在某商家名下的待评价成交数（v1.0.1）：
        /// 口径 = 谈成回执 + 窗口内 + 尚未评价；个人寻货单量级小，逐单判断可读性优先。
        /// </summary>
        private async Task<int> CountPendingReviewsAsync(
            Guid userId, Guid merchantId, int windowDays, CancellationToken cancellationToken)
        {
            var demands = await _demandRepository.GetByPublisherAsync(userId, cancellationToken);
            var count = 0;

            foreach (var demand in demands.Where(d => d.SelectedResponseId.HasValue))
            {
                var responses = await _responseRepository.GetByDemandAsync(demand.Id, cancellationToken);
                var selected = responses.FirstOrDefault(r => r.Id == demand.SelectedResponseId);
                if (selected is null || selected.MerchantId != merchantId) continue;
                if (selected.FeedbackOutcome != SourcingDealOutcome.Confirmed) continue;

                var reviewed = await _reviewRepository.GetByDemandAsync(
                    demand.Id, ReviewDirection.BuyerToMerchant, cancellationToken);
                if (reviewed is not null) continue;

                var anchor = selected.ConfirmedAt ?? selected.FeedbackAt;
                if (anchor is null || DateTime.UtcNow > anchor.Value.AddDays(windowDays)) continue;
                count++;
            }

            return count;
        }
    }
}
