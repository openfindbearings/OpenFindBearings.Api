using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 商城货架投影（v3.0.0 货架读模型）：由轴承商家报价与商品目录投影而来。
    /// 商城、订单、营销只认本表的 OfferId；底层是 MerchantBearings 还是 Products 由 SourceType 区分。
    /// 投影在审核通过、上下架、改价时同步维护，另有每日全量重建任务兜底。
    /// </summary>
    public class Offer : BaseEntity
    {
        /// <summary>来源类型：轴承商家报价 / 商品</summary>
        public OfferSourceType SourceType { get; private set; }

        /// <summary>来源主键（MerchantBearingId 或 ProductId）</summary>
        public Guid SourceId { get; private set; }

        /// <summary>卖家类型：商家 / 平台</summary>
        public OfferSellerType SellerType { get; private set; }

        /// <summary>货架品类：轴承 / 实物 / 服务权益</summary>
        public OfferKind Kind { get; private set; }

        /// <summary>展示标题（型号或商品名）</summary>
        public string Title { get; private set; } = string.Empty;

        /// <summary>封面图</summary>
        public string? CoverImage { get; private set; }

        /// <summary>定价模式（开源仅 Cash / Points；Mixed 由闭源交易版启用）</summary>
        public ProductPriceMode PriceMode { get; private set; }

        /// <summary>现金价格</summary>
        public decimal? CashPrice { get; private set; }

        /// <summary>积分价格</summary>
        public int? PointsPrice { get; private set; }

        /// <summary>最高积分抵扣额度（闭源预留，开源恒为空）</summary>
        public int? PointsDeductCap { get; private set; }

        /// <summary>库存（空=不限量）</summary>
        public int? Stock { get; private set; }

        /// <summary>是否通过审核并上架</summary>
        public bool Sellable { get; private set; }

        /// <summary>排序权重（小者靠前）</summary>
        public int SortWeight { get; private set; }

        /// <summary>来源更新时间（用于增量重建判断）</summary>
        public DateTime SourceUpdatedAt { get; private set; }

        /// <summary>EF 无参构造</summary>
        protected Offer() { }

        /// <summary>
        /// 创建或更新货架投影。调用方传入来源当前快照，本方法只负责字段落地。
        /// </summary>
        public void Sync(OfferSourceType sourceType, Guid sourceId, OfferSellerType sellerType,
            OfferKind kind, string title, string? coverImage, ProductPriceMode priceMode,
            decimal? cashPrice, int? pointsPrice, int? pointsDeductCap, int? stock,
            bool sellable, int sortWeight, DateTime sourceUpdatedAt)
        {
            SourceType = sourceType;
            SourceId = sourceId;
            SellerType = sellerType;
            Kind = kind;
            Title = title;
            CoverImage = coverImage;
            PriceMode = priceMode;
            CashPrice = cashPrice;
            PointsPrice = pointsPrice;
            PointsDeductCap = pointsDeductCap;
            Stock = stock;
            Sellable = sellable;
            SortWeight = sortWeight;
            SourceUpdatedAt = sourceUpdatedAt;
            IsActive = true;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>新建投影（首次同步时使用）</summary>
        public static Offer Create(OfferSourceType sourceType, Guid sourceId, OfferSellerType sellerType,
            OfferKind kind, string title, string? coverImage, ProductPriceMode priceMode,
            decimal? cashPrice, int? pointsPrice, int? pointsDeductCap, int? stock,
            bool sellable, int sortWeight, DateTime sourceUpdatedAt)
        {
            var offer = new Offer { CreatedAt = DateTime.UtcNow };
            offer.Sync(sourceType, sourceId, sellerType, kind, title, coverImage, priceMode,
                cashPrice, pointsPrice, pointsDeductCap, stock, sellable, sortWeight, sourceUpdatedAt);
            return offer;
        }

        /// <summary>下架/删除来源时标记不可售</summary>
        public void MarkUnsellable()
        {
            Sellable = false;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}