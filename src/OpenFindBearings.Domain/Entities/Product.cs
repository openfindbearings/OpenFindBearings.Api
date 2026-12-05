using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 商城商品（v3.0.0 商品域重构）：非轴承货源的一切可售/可兑对象，含实物商品与服务类权益。
    /// 替代原 MallItem（置顶卡与商家礼品曾在同一张表混合存储）。
    /// 轴承现货仍由 MerchantBearings 表达，不进入本表。
    /// </summary>
    public class Product : BaseEntity
    {
        /// <summary>商品键（唯一，履约策略与幂等前缀依据，如 pin_24h）</summary>
        public string Key { get; private set; } = string.Empty;

        /// <summary>商品形态：实物或服务</summary>
        public ProductKind Kind { get; private set; } = ProductKind.Physical;

        /// <summary>商品名（用户可见）</summary>
        public string Name { get; private set; } = string.Empty;

        /// <summary>描述/权益说明（用户可见）</summary>
        public string Description { get; private set; } = string.Empty;

        /// <summary>图标名（前端 Icon 组件键）或图片键</summary>
        public string Icon { get; private set; } = "gift";

        /// <summary>归属商户 ID（空=平台自营；非空=该商户发布的商品）</summary>
        public Guid? OwnerMerchantId { get; private set; }

        /// <summary>发行方（平台/商家），结算路由依据</summary>
        public ProductIssuerType IssuerType { get; private set; } = ProductIssuerType.Platform;

        /// <summary>定价模式（开源仅积分；纯钱与混合由闭源交易版启用）</summary>
        public ProductPriceMode PriceMode { get; private set; } = ProductPriceMode.Points;

        /// <summary>积分价格（PriceMode 含积分时有效）</summary>
        public int PointsPrice { get; private set; }

        /// <summary>现金价格（PriceMode 含现金时有效，开源恒空）</summary>
        public decimal? CashPrice { get; private set; }

        /// <summary>最高积分抵扣额度（闭源交易版预留，开源恒空）</summary>
        public int? PointsDeductCap { get; private set; }

        /// <summary>服务类权益时长（小时）：置顶卡=置顶时长；实物商品为空</summary>
        public int? DurationHours { get; private set; }

        /// <summary>服务作用对象类型：1=商家在售商品 / 2=个人寻货需求；实物商品为空</summary>
        public int? TargetKind { get; private set; }

        /// <summary>服务类扩展参数（JSON，闭源交易版可按需扩展，不新增列）</summary>
        public string? ServiceSpec { get; private set; }

        /// <summary>库存（-1=不限量）</summary>
        public int Stock { get; private set; } = -1;

        /// <summary>已售数量（限量商品扣减依据）</summary>
        public int SoldCount { get; private set; }

        /// <summary>是否上架</summary>
        public bool Enabled { get; private set; } = true;

        /// <summary>排序权重（小者靠前）</summary>
        public int SortOrder { get; private set; }

        /// <summary>审核状态（平台服务商品免审，商家商品需审核）</summary>
        public ProductAuditState AuditState { get; private set; }

        /// <summary>审核备注（驳回原因/定档说明）</summary>
        public string? AuditRemark { get; private set; }

        /// <summary>置顶对象=商家在售商品</summary>
        public const int TargetKindBearing = 1;

        /// <summary>置顶对象=个人寻货需求</summary>
        public const int TargetKindDemand = 2;

        /// <summary>是否商家商品（需审核与结算）</summary>
        public bool IsMerchantProduct => OwnerMerchantId.HasValue;

        /// <summary>是否可售（审核通过 + 上架 + 有效 + 有库存）</summary>
        public bool IsSellable => (!IsMerchantProduct || AuditState == ProductAuditState.Approved) && Enabled && IsActive && HasStock();

        /// <summary>EF 无参构造</summary>
        protected Product() { }

        /// <summary>
        /// 创建平台服务类商品（置顶卡、次数包等）：免审、直接上架。
        /// </summary>
        public static Product CreateService(string key, string name, string description, string icon,
            int pointsPrice, int? durationHours, int stock, int sortOrder, int targetKind = TargetKindBearing,
            string? serviceSpec = null)
        {
            return new Product
            {
                Key = key,
                Kind = ProductKind.Service,
                Name = name,
                Description = description,
                Icon = icon,
                IssuerType = ProductIssuerType.Platform,
                PriceMode = ProductPriceMode.Points,
                PointsPrice = pointsPrice,
                DurationHours = durationHours,
                TargetKind = targetKind,
                ServiceSpec = serviceSpec,
                Stock = stock,
                SortOrder = sortOrder,
                AuditState = ProductAuditState.NotApplicable,
                Enabled = true,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
        }

        /// <summary>
        /// 商家申请发布实物商品：进入待审、默认下架；平台审核定档后才可兑换。
        /// Key 由调用方生成（全局唯一），审核只改价不改 Key。
        /// </summary>
        public static Product CreateGift(string key, Guid ownerMerchantId, string name,
            string description, string imageKey, int stock)
        {
            return new Product
            {
                Key = key,
                Kind = ProductKind.Physical,
                Name = name,
                Description = description,
                Icon = imageKey,
                OwnerMerchantId = ownerMerchantId,
                IssuerType = ProductIssuerType.Merchant,
                PriceMode = ProductPriceMode.Points,
                PointsPrice = 0,
                Stock = stock,
                SortOrder = 100,
                AuditState = ProductAuditState.Pending,
                Enabled = false,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
        }

        /// <summary>审核通过并定档：平台统一定积分价，放行上架</summary>
        public void PassAudit(int pointsPrice, string? remark)
        {
            PointsPrice = pointsPrice;
            AuditState = ProductAuditState.Approved;
            AuditRemark = remark;
            Enabled = true;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>审核驳回（原因商户可见，可修改后重新申请）</summary>
        public void RejectAudit(string reason)
        {
            AuditState = ProductAuditState.Rejected;
            AuditRemark = reason;
            Enabled = false;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>商家主动下架自己的商品（存量订单不受影响）</summary>
        public void TakeOffShelfByOwner()
        {
            Enabled = false;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>是否还有库存（-1 不限；否则 SoldCount &lt; Stock）</summary>
        public bool HasStock() => Stock < 0 || SoldCount < Stock;

        /// <summary>扣库存（兑换履约成功后调用，限量商品超卖守卫由调用方在事务内重读保证）</summary>
        public void ConsumeStock()
        {
            SoldCount++;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>
        /// 平台编辑（价格/库存/上下架/文案/排序）。Key 与 Kind 不可变——履约策略与历史订单快照都锚定它们。
        /// </summary>
        public void Update(string name, string description, string icon, int pointsPrice,
            int? durationHours, int stock, bool enabled, int sortOrder,
            int targetKind = TargetKindBearing)
        {
            Name = name;
            Description = description;
            Icon = icon;
            PointsPrice = pointsPrice;
            DurationHours = durationHours;
            Stock = stock;
            Enabled = enabled;
            SortOrder = sortOrder;
            TargetKind = targetKind;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}