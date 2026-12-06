namespace OpenFindBearings.Domain.Enums
{
    /// <summary>
    /// 商品形态（v3.0.0 商品域）：决定履约方式——实物发货或服务生效。
    /// </summary>
    public enum ProductKind
    {
        /// <summary>实物商品：需要收货信息与发货履约</summary>
        Physical = 1,

        /// <summary>服务类商品：购买后即时生效（置顶卡、次数包等）</summary>
        Service = 2
    }

    /// <summary>
    /// 商品发行方（v3.0.0）：结算路由依据——平台商品进平台账户，商家商品进商家金库。
    /// </summary>
    public enum ProductIssuerType
    {
        /// <summary>平台发行</summary>
        Platform = 1,

        /// <summary>商家发行</summary>
        Merchant = 2
    }

    /// <summary>
    /// 商品定价模式（v3.0.0）：开源仅积分；纯钱与混合支付由闭源交易版启用。
    /// </summary>
    public enum ProductPriceMode
    {
        /// <summary>纯积分</summary>
        Points = 1,

        /// <summary>纯现金</summary>
        Cash = 2,

        /// <summary>积分加现金（闭源交易版预留）</summary>
        Mixed = 3
    }

    /// <summary>
    /// 商品审核状态（v3.0.0）：平台服务商品免审，商家商品需审核定档。
    /// </summary>
    public enum ProductAuditState
    {
        /// <summary>平台内置商品，无需审核</summary>
        NotApplicable = 0,

        /// <summary>待审核（商家提交后）</summary>
        Pending = 1,

        /// <summary>已通过（平台定档放行）</summary>
        Approved = 2,

        /// <summary>已驳回（平台拒绝，商家可见原因）</summary>
        Rejected = 3
    }

    /// <summary>
    /// 商品订单状态（v3.0.0）：服务权益自动履约，正常路径在同一事务内 Pending 转 Fulfilled。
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
    /// 商品订单发货状态（v3.0.0）：虚拟权益不适用，实物走待发货到已发货到已收货。
    /// </summary>
    public enum ProductOrderShipStatus
    {
        /// <summary>不适用（虚拟权益）</summary>
        NotApplicable = 0,

        /// <summary>待发货</summary>
        ToShip = 1,

        /// <summary>已发货</summary>
        Shipped = 2,

        /// <summary>已收货（结算前置）</summary>
        Received = 3,

        /// <summary>已退款</summary>
        Refunded = 4
    }

    /// <summary>
    /// 货架投影来源类型（v3.0.0）：轴承商家报价或通用商品。
    /// </summary>
    public enum OfferSourceType
    {
        /// <summary>轴承商家报价（MerchantBearing）</summary>
        Bearing = 1,

        /// <summary>通用商品（Product）</summary>
        Product = 2
    }

    /// <summary>
    /// 货架卖家类型（v3.0.0）。
    /// </summary>
    public enum OfferSellerType
    {
        /// <summary>商家</summary>
        Merchant = 1,

        /// <summary>平台</summary>
        Platform = 2
    }

    /// <summary>
    /// 货架品类（v3.0.0）：前端标签与排序分层依据。
    /// </summary>
    public enum OfferKind
    {
        /// <summary>轴承货源</summary>
        Bearing = 1,

        /// <summary>实物商品</summary>
        Physical = 2,

        /// <summary>服务权益</summary>
        Service = 3
    }

    /// <summary>
    /// 订单类型（v3.2.0）：兑换单走积分商城，交易单由闭源交易域写入。
    /// </summary>
    public enum OrderType
    {
        /// <summary>积分兑换订单（开源）</summary>
        Exchange = 1,

        /// <summary>交易订单（闭源交易域预留）</summary>
        Trade = 2
    }

    /// <summary>
    /// 权益持有状态（v3.1.0）：开源即时使用时恒为 Active；闭源囤积模式下先 Unused，使用时激活。
    /// </summary>
    public enum UserBenefitStatus
    {
        /// <summary>已购买未使用（闭源囤积）</summary>
        Unused = 0,

        /// <summary>生效中</summary>
        Active = 1,

        /// <summary>已用完（次数型归零）</summary>
        Used = 2,

        /// <summary>已过期</summary>
        Expired = 3
    }
}