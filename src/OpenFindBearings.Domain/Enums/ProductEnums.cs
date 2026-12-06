namespace OpenFindBearings.Domain.Enums
{
    /// <summary>
    /// 商品形态：开源商城只提供服务类权益（购买后即时生效）。
    /// 实物商品交易由独立交易服务承接，不进入开源商品域。
    /// </summary>
    public enum ProductKind
    {
        /// <summary>服务类商品：购买后即时生效（置顶卡、次数包等）</summary>
        Service = 2
    }

    /// <summary>
    /// 商品发行方：平台发行的服务权益。
    /// </summary>
    public enum ProductIssuerType
    {
        /// <summary>平台发行</summary>
        Platform = 1,

        /// <summary>商家发行</summary>
        Merchant = 2
    }

    /// <summary>
    /// 商品审核状态（平台服务商品免审）。
    /// </summary>
    public enum ProductAuditState
    {
        /// <summary>平台内置商品，无需审核</summary>
        NotApplicable = 0,

        /// <summary>待审核</summary>
        Pending = 1,

        /// <summary>已通过</summary>
        Approved = 2,

        /// <summary>已驳回</summary>
        Rejected = 3
    }

    /// <summary>
    /// 服务权益订单状态：正常路径在同一事务内 Pending 转 Fulfilled。
    /// </summary>
    public enum ProductOrderStatus
    {
        /// <summary>已创建待履约</summary>
        Pending = 0,

        /// <summary>已履约（权益已生效）</summary>
        Fulfilled = 1,

        /// <summary>履约失败（已退分）</summary>
        Failed = 2,

        /// <summary>已退款（原路退分）</summary>
        Refunded = 3
    }

    /// <summary>
    /// 货架投影来源类型：轴承商家报价或服务权益商品。
    /// </summary>
    public enum OfferSourceType
    {
        /// <summary>轴承商家报价（MerchantBearing）</summary>
        Bearing = 1,

        /// <summary>服务权益商品（Product）</summary>
        Product = 2
    }

    /// <summary>
    /// 货架卖家类型。
    /// </summary>
    public enum OfferSellerType
    {
        /// <summary>商家</summary>
        Merchant = 1,

        /// <summary>平台</summary>
        Platform = 2
    }

    /// <summary>
    /// 货架品类：前端标签与排序分层依据。
    /// </summary>
    public enum OfferKind
    {
        /// <summary>轴承货源</summary>
        Bearing = 1,

        /// <summary>服务权益</summary>
        Service = 3
    }

    /// <summary>
    /// 权益持有状态。
    /// </summary>
    public enum UserBenefitStatus
    {
        /// <summary>生效中</summary>
        Active = 1,

        /// <summary>已过期</summary>
        Expired = 3
    }
}