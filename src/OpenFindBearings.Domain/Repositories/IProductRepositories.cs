using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Domain.Repositories
{
    /// <summary>
    /// 服务权益目录仓储：目录读取与平台写操作。
    /// 价格与上下架实时读不缓存——平台改价即时生效。
    /// </summary>
    public interface IProductRepository
    {
        /// <summary>可售商品（上架 + 有库存），按 SortOrder 升序</summary>
        Task<List<Product>> GetSellableAsync(CancellationToken cancellationToken = default);

        /// <summary>全量目录（含停用，平台管理页数据源）</summary>
        Task<List<Product>> GetAllAsync(CancellationToken cancellationToken = default);

        /// <summary>按主键取（兑换/编辑路径，事务内重读）</summary>
        Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>批量按主键取（权益列表联查商品名，避免 N+1）</summary>
        Task<List<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

        /// <summary>新增商品</summary>
        Task AddAsync(Product product, CancellationToken cancellationToken = default);

        /// <summary>标记更新（UnitOfWork 统一提交）</summary>
        Task UpdateAsync(Product product, CancellationToken cancellationToken = default);

        /// <summary>商户彻底删除时连带清其商品行（历史遗留兼容，服务权益归平台）</summary>
        Task<int> DeleteByOwnerAsync(Guid merchantId, CancellationToken cancellationToken = default);

        /// <summary>商户退出时全量下架商品（保留行供历史订单快照）</summary>
        Task<int> OffShelfByOwnerAsync(Guid merchantId, CancellationToken cancellationToken = default);

        /// <summary>投影重建数据源：按更新时间倒序分页读取全部商品</summary>
        Task<List<Product>> GetForRebuildAsync(int skip, int take, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 权益兑换订单仓储：兑换凭据写入 + 我的订单分页 + 注销级联清理。
    /// </summary>
    public interface IProductOrderRepository
    {
        /// <summary>新增订单（与扣分同事务）</summary>
        Task AddAsync(ProductOrder order, CancellationToken cancellationToken = default);

        /// <summary>我的订单分页（时间倒序）</summary>
        Task<(List<ProductOrder> Items, int Total)> GetByUserPagedAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken = default);

        /// <summary>我的订单计数（我的页角标）</summary>
        Task<int> CountByUserAsync(Guid userId, CancellationToken cancellationToken = default);

        /// <summary>按 ID 取（平台退款处理）</summary>
        Task<ProductOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>标记更新（履约状态推进）</summary>
        Task UpdateAsync(ProductOrder order, CancellationToken cancellationToken = default);

        /// <summary>删除用户全部订单（注销清理级联）</summary>
        Task<int> DeleteByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

        /// <summary>按 ID 连同商品取（退款归属校验需要）</summary>
        Task<(ProductOrder? Order, Product? Product)> GetWithProductAsync(Guid orderId, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 权益持有仓储：记录购买后的生效凭据与次数余额。
    /// </summary>
    public interface IUserBenefitRepository
    {
        /// <summary>新增持有记录</summary>
        Task AddAsync(UserBenefit benefit, CancellationToken cancellationToken = default);

        /// <summary>某用户当前有效的权益记录（可按类型过滤）</summary>
        Task<List<UserBenefit>> GetActiveAsync(Guid userId, string? benefitType, CancellationToken cancellationToken = default);

        /// <summary>我的权益分页：1=生效中（按 EndAt 惰性判过期）/ 3=已过期，null=全部</summary>
        Task<(List<UserBenefit> Items, int Total)> GetByUserPagedAsync(Guid userId, int? status, int page, int pageSize,
            CancellationToken cancellationToken = default);

        /// <summary>标记更新（次数扣减等）</summary>
        Task UpdateAsync(UserBenefit benefit, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 货架投影仓储（读模型）：商城只读本表。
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