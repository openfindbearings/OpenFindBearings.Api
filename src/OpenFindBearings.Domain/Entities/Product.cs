using OpenFindBearings.Domain.Abstractions;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 平台服务权益商品（置顶卡等）：购买后即时生效，无物流履约。
    /// 本表只承载服务类商品（如置顶卡），不含实物履约信息。
    /// </summary>
    public class Product : BaseEntity
    {
        /// <summary>商品键（唯一，履约策略与幂等前缀依据，如 pin_24h）</summary>
        public string Key { get; private set; } = string.Empty;

        /// <summary>商品名（用户可见）</summary>
        public string Name { get; private set; } = string.Empty;

        /// <summary>描述/权益说明（用户可见）</summary>
        public string Description { get; private set; } = string.Empty;

        /// <summary>图标名（前端 Icon 组件键）</summary>
        public string Icon { get; private set; } = "gift";

        /// <summary>积分价格</summary>
        public int PointsPrice { get; private set; }

        /// <summary>服务类权益时长（小时）：置顶卡=置顶时长</summary>
        public int? DurationHours { get; private set; }

        /// <summary>服务作用对象类型：1=商家在售商品 / 2=个人寻货需求</summary>
        public int? TargetKind { get; private set; }

        /// <summary>库存（-1=不限量）</summary>
        public int Stock { get; private set; } = -1;

        /// <summary>已售数量（限量商品扣减依据）</summary>
        public int SoldCount { get; private set; }

        /// <summary>是否上架</summary>
        public bool Enabled { get; private set; } = true;

        /// <summary>排序权重（小者靠前）</summary>
        public int SortOrder { get; private set; }

        /// <summary>置顶对象=商家在售商品</summary>
        public const int TargetKindBearing = 1;

        /// <summary>置顶对象=个人寻货需求</summary>
        public const int TargetKindDemand = 2;

        /// <summary>是否可售（上架 + 有效 + 有库存）</summary>
        public bool IsSellable => Enabled && IsActive && HasStock();

        /// <summary>EF 无参构造</summary>
        protected Product() { }

        /// <summary>创建平台服务类商品（置顶卡等）：直接上架</summary>
        public static Product CreateService(string key, string name, string description, string icon,
            int pointsPrice, int? durationHours, int stock, int sortOrder, int targetKind = TargetKindBearing)
        {
            return new Product
            {
                Key = key,
                Name = name,
                Description = description,
                Icon = icon,
                PointsPrice = pointsPrice,
                DurationHours = durationHours,
                TargetKind = targetKind,
                Stock = stock,
                SortOrder = sortOrder,
                Enabled = true,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
        }

        /// <summary>是否还有库存（-1 不限；否则 SoldCount &lt; Stock）</summary>
        public bool HasStock() => Stock < 0 || SoldCount < Stock;

        /// <summary>扣库存（兑换履约成功后调用）</summary>
        public void ConsumeStock()
        {
            SoldCount++;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>平台编辑（价格/库存/上下架/文案/排序）。Key 不可变——履约策略与历史订单快照都锚定它。</summary>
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