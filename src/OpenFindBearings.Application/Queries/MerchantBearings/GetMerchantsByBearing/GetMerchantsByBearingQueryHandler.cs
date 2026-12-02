using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.MerchantBearings.GetMerchantsByBearing;

/// <summary>
/// 获取销售指定轴承的商家列表处理器
/// 经商家轴承关联仓储按轴承反查商家，并按商家ID去重、可选在售筛选、内存分页
/// </summary>
public class GetMerchantsByBearingQueryHandler : IRequestHandler<GetMerchantsByBearingQuery, PagedResult<BearingMerchantDto>>
{
    private readonly IMerchantBearingRepository _merchantBearingRepository;
    // 改动说明（v1.0.0 评价系统）：在售商家行展示评分，选人依据
    private readonly ITradeReviewRepository _reviewRepository;
    private readonly ReviewSettings _reviewSettings;
    private readonly ILogger<GetMerchantsByBearingQueryHandler> _logger;

    public GetMerchantsByBearingQueryHandler(
        IMerchantBearingRepository merchantBearingRepository,
        ITradeReviewRepository reviewRepository,
        ReviewSettings reviewSettings,
        ILogger<GetMerchantsByBearingQueryHandler> logger)
    {
        _merchantBearingRepository = merchantBearingRepository;
        _reviewRepository = reviewRepository;
        _reviewSettings = reviewSettings;
        _logger = logger;
    }

    public async Task<PagedResult<BearingMerchantDto>> Handle(
        GetMerchantsByBearingQuery request,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("获取轴承在售商家: BearingId={BearingId}, OnlyOnSale={OnlyOnSale}",
            request.BearingId, request.OnlyOnSale);

        // 改动说明：按轴承反查所有商家轴承关联（含 Merchant 导航），再据此得到在售商家列表
        var relations = await _merchantBearingRepository.GetByBearingAsync(request.BearingId, cancellationToken);

        // 改动说明（v2.3.0 商城置顶卡）：置顶判定统一用本次查询的同一 now，避免同页不同商家口径漂移
        var now = DateTime.UtcNow;

        // v2.15.0 状态统一：在售口径 = 审核通过且在售/补货中（仅已下架与未审商品的商家被排除）
        var merchants = relations
            .Where(mb => !request.OnlyOnSale.HasValue || !request.OnlyOnSale.Value
                || (mb.ReviewStatus == ListingReviewStatus.Approved
                    && (mb.SaleState == SaleState.OnSale || mb.SaleState == SaleState.Restocking)))
            .Where(mb => mb.Merchant != null)
            .GroupBy(mb => mb.Merchant!.Id)
            .Select(g =>
            {
                // 同一商家多条关联取最优条目（在售优先），价格用该条目自己的报价
                var best = g.OrderByDescending(mb => mb.SaleState == SaleState.OnSale).First();
                // 改动说明（v2.3.0 商城置顶卡）：商家级置顶态取该商家所有关联里最晚的未过期置顶——
                // 置顶是"买曝光"，只要有一条在置顶期，该商家就排前面并带角标
                var pinnedUntil = g.Where(mb => mb.PinnedUntil.HasValue && mb.PinnedUntil.Value > now)
                    .Select(mb => mb.PinnedUntil!.Value)
                    .DefaultIfEmpty(DateTime.MinValue)
                    .Max();
                return new
                {
                    Dto = new BearingMerchantDto
                    {
                        MerchantId = g.Key,
                        MerchantName = best.Merchant!.Name,
                        Price = best.PriceDescription,
                        // 改动说明（v1.59.22 对比视图）：透出库存/起订量/报价更新时间，供型号详情按列并列展示
                        StockDescription = best.StockDescription,
                        MinOrderDescription = best.MinOrderDescription,
                        PriceUpdatedAt = best.PriceUpdatedAt,
                        SaleState = best.SaleState,
                        RestockEta = best.RestockEta,
                        // 改动说明（v1.6.0 数据可信联动）：透出认证标记——行动门"询价只对认证商家开放"的判定依据
                        IsVerified = best.Merchant!.IsVerified,
                        // 改动说明（v2.21.2 邀请候选口径）：透出"可邀请"判定（认证 + 生效 + 未软删），
                        //   前端据此隐藏不可邀商家的邀请入口并把它排除出默认全选——否则停用/软删商户
                        //   被勾进邀请单后会被服务端逐家校验拒绝，整单发不出去
                        Invitable = best.Merchant!.IsVerified
                            && best.Merchant.Status == MerchantStatus.Active
                            && best.Merchant.IsActive,
                        // 改动说明（v1.57.1 双徽章并列）：透出商家卡级与卡级展示名，
                        //   认证（类型）与卡级（等级）在前端并列展示，互不覆盖
                        Grade = (int)best.Merchant!.Grade,
                        GradeDisplay = best.Merchant!.GetGradeDisplayName(),
                        IsPinned = pinnedUntil > DateTime.MinValue,
                        PinnedUntil = pinnedUntil > DateTime.MinValue ? pinnedUntil : null,
                        // 改动说明（v2.22.0 商家商品图）：透出该商家此型号的实拍首图，
                        //   型号详情「在售商家」行用它代替统一主图，让买家看到各家真实货物
                        CoverImageUrl = best.CoverImageUrl,
                        // 改动说明（v2.22.3 互联网数据展示）：标记互联网来源商家，
                        //   前端在"其他在售"段给它加「互联网数据」小标，并把联系方式按公开数据口径展示
                        IsInternetSource = best.Merchant!.DataSource?.SourceType == DataSourceType.Internet,
                        // 改动说明（v1.59.8 互联网数据公开口径）：互联网来源商家属公开抓取数据，手机与固话都原样下发，
                        //   前端可直接拨打；认证/其他商家仍恒 null，号码走寻货撮合互给
                        ContactPhone = best.Merchant!.DataSource?.SourceType == DataSourceType.Internet
                            ? (best.Merchant!.Contact?.Mobile ?? best.Merchant!.Contact?.Phone)
                            : null
                    },
                    // 改动说明（v2.15.0 搜索权重批次）：携带商家等级序数用于排序（与商家搜索同口径）
                    GradeRank = best.Merchant!.Grade.Rank()
                };
            })
            // 置顶商家优先；其次按商家等级序数（等级高者靠前）；LINQ OrderBy 为稳定排序，其余保持原有相对顺序
            .OrderByDescending(x => x.Dto.IsPinned)
            .ThenByDescending(x => x.GradeRank)
            .Select(x => x.Dto)
            .ToList();
        var total = merchants.Count;
        var paged = merchants
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToList();

        // 改动说明（v1.0.0 评价系统）：批量取本页商家的评分聚合，一次查询避免 N+1
        if (paged.Count > 0)
        {
            var reviewOptions = await _reviewSettings.GetAsync(cancellationToken);
            // 改动说明（v1.0.1）：总开关关闭时不展示评分，避免"列表已隐藏、行上还有星级"的口径漂移
            if (reviewOptions.Enabled)
            {
                var summaries = await _reviewRepository.GetRatingSummaryBatchAsync(
                    paged.Select(x => x.MerchantId), cancellationToken);
                foreach (var item in paged)
                {
                    if (!summaries.TryGetValue(item.MerchantId, out var summary)) continue;
                    item.RatingCount = summary.Count;
                    // 不足最少样本数时不下发平均分，避免 1 条 1 星毁店
                    item.RatingAverage = summary.Count >= reviewOptions.MinCountForAverage ? summary.Average : null;
                }
            }
        }

        return new PagedResult<BearingMerchantDto>
        {
            Items = paged,
            TotalCount = total,
            Page = request.Page,
            PageSize = request.PageSize
        };
    }
}

/// <summary>
/// 轴承商家列表行 DTO（v1.36.0）：对齐 BFF BearingMerchantItem 契约——
/// 商家公开摘要 + 该商家对此轴承的报价与三态（在售/补货中徽标）
/// </summary>
public class BearingMerchantDto
{
    /// <summary>商家ID</summary>
    public Guid MerchantId { get; set; }

    /// <summary>商家名称</summary>
    public string MerchantName { get; set; } = string.Empty;

    /// <summary>该商家对此轴承的报价描述（可空）</summary>
    public string? Price { get; set; }

    /// <summary>销售状态（v2.15.0）：0=已下架 1=出售中 2=补货中（前端据此渲染在售/补货徽标）</summary>
    public SaleState SaleState { get; set; }

    /// <summary>补货预计到货时间（自由文本，可空）</summary>
    public string? RestockEta { get; set; }

    /// <summary>商家是否已认证（v1.6.0 数据可信联动；询价行动门只对认证商家开放）</summary>
    public bool IsVerified { get; set; }

    /// <summary>
    /// 是否可被邀请（v2.21.2）：认证 + 生效（Status=Active）+ 未软删（IsActive）
    /// 改动说明：邀请候选与邀请入口的唯一判定依据——未认证、已停用、已删除的商家收不到通知或无法应答
    /// </summary>
    public bool Invitable { get; set; }

    /// <summary>商家卡级枚举值（v1.57.1 双徽章并列：1注册商户/2铜卡/3银卡/4金卡，与认证独立）</summary>
    public int Grade { get; set; }

    /// <summary>商家卡级展示名（v1.57.1：注册商户/铜卡/银卡/金卡）</summary>
    public string GradeDisplay { get; set; } = string.Empty;

    /// <summary>是否处于置顶期（v2.3.0 商城置顶卡；前端渲染"置顶"角标）</summary>
    public bool IsPinned { get; set; }

    /// <summary>置顶到期时间（UTC，可空；前端可做剩余时长提示）</summary>
    public DateTime? PinnedUntil { get; set; }

    /// <summary>
    /// 该商家此型号的实拍首图（v2.22.0）：商家商品自己的图，未上传时为 null，
    /// 此时前端不显示缩略图（型号主图已在页面顶部，无需重复）
    /// </summary>
    public string? CoverImageUrl { get; set; }

    /// <summary>
    /// 是否互联网来源商家（v2.22.3）：无账号、未认证的公开抓取数据，
    /// 前端在"其他在售"段标注「互联网数据」，不提供邀请入口
    /// </summary>
    public bool IsInternetSource { get; set; }

    /// <summary>
    /// 互联网来源商家的可公开联系电话（v2.22.3）：手机号已脱敏、固话原样；
    /// 非互联网来源商家恒为 null（认证商家号码在寻货撮合达成后互给）
    /// </summary>
    public string? ContactPhone { get; set; }

    /// <summary>库存描述原文（v1.59.22）：如「现货」「期货 30 天」，未填写为 null</summary>
    public string? StockDescription { get; set; }

    /// <summary>最小起订量原文（v1.59.22）：如「10 套起订」，未填写为 null</summary>
    public string? MinOrderDescription { get; set; }

    /// <summary>报价最后变更时间（v1.59.22）：仅在报价文本变化时刷新，null 表示从未改过报价</summary>
    public DateTime? PriceUpdatedAt { get; set; }

    /// <summary>评价平均分（v1.0.0 评价系统；不足最少样本数时为 null）</summary>
    public double? RatingAverage { get; set; }

    /// <summary>已发布评价条数</summary>
    public int RatingCount { get; set; }
}
