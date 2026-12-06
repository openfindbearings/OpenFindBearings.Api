using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Domain.Repositories
{
    /// <summary>
    /// 商品目录仓储（v3.0.0 商品域）：目录读取与商家/平台写操作。
    /// 价格与上下架实时读不缓存——平台改价即时生效。
    /// </summary>
    public interface IProductRepository
    {
        /// <summary>可售商品（审核通过 + 上架），按 SortOrder 升序</summary>
        Task<List<Product>> GetSellableAsync(CancellationToken cancellationToken = default);

        /// <summary>全量目录（含停用，平台管理页数据源）</summary>
        Task<List<Product>> GetAllAsync(CancellationToken cancellationToken = default);

        /// <summary>按主键取（兑换/编辑路径，事务内重读）</summary>
        Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>批量按主键取（权益列表联查商品名，避免 N+1）</summary>
        Task<List<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

        /// <summary>新增商品</summary>
        Task AddAsync(Product product, CancellationToken cancellationToken = default);

        /// <summary>某商户的商品列表（含各审核态，时间倒序）</summary>
        Task<List<Product>> GetByOwnerAsync(Guid merchantId, CancellationToken cancellationToken = default);

        /// <summary>待审商家商品队列（平台审核数据源）</summary>
        Task<List<Product>> GetPendingAsync(CancellationToken cancellationToken = default);

        /// <summary>标记更新（UnitOfWork 统一提交）</summary>
        Task UpdateAsync(Product product, CancellationToken cancellationToken = default);

        /// <summary>商户彻底删除时连带硬删其商品行</summary>
        Task<int> DeleteByOwnerAsync(Guid merchantId, CancellationToken cancellationToken = default);

        /// <summary>商户退出时全量下架商品（保留行供历史订单快照，仅停售）</summary>
        Task<int> OffShelfByOwnerAsync(Guid merchantId, CancellationToken cancellationToken = default);

        /// <summary>投影重建数据源：按更新时间倒序分页读取全部商品</summary>
        Task<List<Product>> GetForRebuildAsync(int skip, int take, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 商品订单仓储（v3.0.0）：兑换凭据写入 + 我的订单分页 + 注销级联清理。
    /// </summary>
    public interface IProductOrderRepository
    {
        /// <summary>新增订单（与扣分同事务）</summary>
        Task AddAsync(ProductOrder order, CancellationToken cancellationToken = default);

        /// <summary>我的订单分页（时间倒序）</summary>
        Task<(List<ProductOrder> Items, int Total)> GetByUserPagedAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken = default);

        /// <summary>我的订单计数（v3.2.1 我的页角标：可按发货状态过滤，null 为全部）</summary>
        Task<int> CountByUserAsync(Guid userId, int? shipStatus, CancellationToken cancellationToken = default);

        /// <summary>按 ID 取（平台退款/争议处理）</summary>
        Task<ProductOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>标记更新（履约状态推进）</summary>
        Task UpdateAsync(ProductOrder order, CancellationToken cancellationToken = default);

        /// <summary>删除用户全部订单（注销清理级联）</summary>
        Task<int> DeleteByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

        /// <summary>按 ID 连同商品取（商家发货/结算归属需要）</summary>
        Task<(ProductOrder? Order, Product? Product)> GetWithProductAsync(Guid orderId, CancellationToken cancellationToken = default);

        /// <summary>商家维度订单分页（待发货/已发货，可按发货状态过滤）</summary>
        Task<(List<ProductOrder> Items, int Total)> GetByOwnerMerchantPagedAsync(
            Guid merchantId, int? shipStatus, int page, int pageSize, CancellationToken cancellationToken = default);

        /// <summary>同一收货电话或地址自指定时间起的有效商品订单数（防刷：同址同机月限 3 单）</summary>
        Task<int> CountGiftReceiverSinceAsync(string phone, string address, DateTime sinceUtc,
            CancellationToken cancellationToken = default);

        /// <summary>扫描发货满 N 天仍未确认的实物单（自动确认收货 Job 数据源）</summary>
        Task<List<ProductOrder>> GetAutoConfirmableAsync(DateTime shippedBeforeUtc, int limit,
            CancellationToken cancellationToken = default);

        /// <summary>平台托管中实物商品单（ShipStatus 1/2 未结算，按创建时间倒序限量）</summary>
        Task<List<ProductOrder>> GetEscrowGiftOrdersAsync(int limit, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 权益持有仓储（v3.0.0 履约域）：记录购买后的生效凭据与次数余额。
    /// </summary>
    public interface IUserBenefitRepository
    {
        /// <summary>新增持有记录</summary>
        Task AddAsync(UserBenefit benefit, CancellationToken cancellationToken = default);

        /// <summary>某用户当前有效的权益记录（可按类型过滤）</summary>
        Task<List<UserBenefit>> GetActiveAsync(Guid userId, string? benefitType, CancellationToken cancellationToken = default);

        /// <summary>我的权益分页（v3.1.0）：1=生效中（按 EndAt 惰性判过期）/ 3=已过期，null=全部</summary>
        Task<(List<UserBenefit> Items, int Total)> GetByUserPagedAsync(Guid userId, int? status, int page, int pageSize,
            CancellationToken cancellationToken = default);

        /// <summary>标记更新（次数扣减等）</summary>
        Task UpdateAsync(UserBenefit benefit, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 货架投影仓储（v3.0.0 读模型）：商城与订单只读本表。
    /// </summary>
    public interface IOfferRepository
    {
        /// <summary>货架分页（可按品类/卖家/关键词过滤，仅可售）</summary>
        Task<(List<Offer> Items, int Total)> GetPagedAsync(int? kind, int? sellerType, string? keyword, int page, int pageSize,
            CancellationToken cancellationToken = default);

        /// <summary>按 OfferId 取</summary>
        Task<Offer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>按来源取（同步投影时判存在）</summary>
        Task<Offer?> GetBySourceAsync(int sourceType, Guid sourceId, CancellationToken cancellationToken = default);

        /// <summary>新增投影</summary>
        Task AddAsync(Offer offer, CancellationToken cancellationToken = default);

        /// <summary>标记更新</summary>
        Task UpdateAsync(Offer offer, CancellationToken cancellationToken = default);

        /// <summary>全量重建前清空（每日任务）</summary>
        Task<int> ClearAsync(CancellationToken cancellationToken = default);
    }
}