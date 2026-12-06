using Microsoft.EntityFrameworkCore;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Infrastructure.Persistence.Data;
using OpenFindBearings.Infrastructure.Persistence.Extensions;

namespace OpenFindBearings.Infrastructure.Persistence.Repositories
{
    /// <summary>
    /// 商品目录仓储实现（v3.0.0）：实时读不缓存，平台改价即时生效。
    /// </summary>
    public class ProductRepository : IProductRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>注入数据库上下文</summary>
        public ProductRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <inheritdoc/>
        public Task<List<Product>> GetSellableAsync(CancellationToken cancellationToken = default)
        {
            return _context.Set<Product>()
                .Where(p => p.Enabled && p.IsActive
                    && (p.OwnerMerchantId == null || p.AuditState == ProductAuditState.Approved))
                .OrderBy(p => p.SortOrder)
                .ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task<List<Product>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _context.Set<Product>()
                .OrderBy(p => p.SortOrder)
                .ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Set<Product>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<List<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
        {
            if (ids.Count == 0) return Task.FromResult(new List<Product>());
            var set = ids.ToList();
            return _context.Set<Product>().Where(p => set.Contains(p.Id)).ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task AddAsync(Product product, CancellationToken cancellationToken = default)
        {
            await _context.Set<Product>().AddAsync(product, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<List<Product>> GetByOwnerAsync(Guid merchantId, CancellationToken cancellationToken = default)
        {
            return _context.Set<Product>()
                .Where(p => p.OwnerMerchantId == merchantId)
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task<List<Product>> GetPendingAsync(CancellationToken cancellationToken = default)
        {
            return _context.Set<Product>()
                .Where(p => p.OwnerMerchantId != null && p.AuditState == ProductAuditState.Pending && p.IsActive)
                .OrderBy(p => p.CreatedAt)
                .ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateAsync(Product product, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(product);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public async Task<int> DeleteByOwnerAsync(Guid merchantId, CancellationToken cancellationToken = default)
        {
            return await _context.Set<Product>()
                .Where(p => p.OwnerMerchantId == merchantId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<int> OffShelfByOwnerAsync(Guid merchantId, CancellationToken cancellationToken = default)
        {
            // 批量下架：保留行供历史订单快照，仅停售
            return await _context.Set<Product>()
                .Where(p => p.OwnerMerchantId == merchantId && p.Enabled)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Enabled, false), cancellationToken);
        }

        /// <inheritdoc/>
        public Task<List<Product>> GetForRebuildAsync(int skip, int take, CancellationToken cancellationToken = default)
        {
            return _context.Set<Product>()
                .OrderByDescending(p => p.UpdatedAt ?? p.CreatedAt)
                .Skip(skip)
                .Take(take)
                .ToListAsync(cancellationToken);
        }
    }

    /// <summary>
    /// 商品订单仓储实现（v3.0.0）：兑换凭据写入、我的订单分页、注销级联清理。
    /// </summary>
    public class ProductOrderRepository : IProductOrderRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>注入数据库上下文</summary>
        public ProductOrderRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <inheritdoc/>
        public async Task AddAsync(ProductOrder order, CancellationToken cancellationToken = default)
        {
            await _context.Set<ProductOrder>().AddAsync(order, cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<(List<ProductOrder> Items, int Total)> GetByUserPagedAsync(
            Guid userId, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<ProductOrder>().Where(o => o.UserId == userId && o.IsActive);
            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(o => o.CreatedAt)
                .Skip((Math.Max(page, 1) - 1) * Math.Clamp(pageSize, 1, 100))
                .Take(Math.Clamp(pageSize, 1, 100))
                .ToListAsync(cancellationToken);
            return (items, total);
        }

        /// <inheritdoc/>
        public Task<int> CountByUserAsync(Guid userId, int? shipStatus, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<ProductOrder>().Where(o => o.UserId == userId && o.IsActive);
            if (shipStatus.HasValue)
                query = query.Where(o => (int)o.ShipStatus == shipStatus.Value);
            return query.CountAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ProductOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Set<ProductOrder>().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateAsync(ProductOrder order, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(order);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public async Task<int> DeleteByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            return await _context.Set<ProductOrder>()
                .Where(o => o.UserId == userId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<(ProductOrder? Order, Product? Product)> GetWithProductAsync(Guid orderId,
            CancellationToken cancellationToken = default)
        {
            var order = await _context.Set<ProductOrder>().FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
            if (order == null) return (null, null);
            var product = await _context.Set<Product>().FirstOrDefaultAsync(p => p.Id == order.ProductId, cancellationToken);
            return (order, product);
        }

        /// <inheritdoc/>
        public async Task<(List<ProductOrder> Items, int Total)> GetByOwnerMerchantPagedAsync(
            Guid merchantId, int? shipStatus, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<ProductOrder>()
                .Where(o => o.IsActive)
                .Join(_context.Set<Product>().Where(p => p.OwnerMerchantId == merchantId),
                    o => o.ProductId, p => p.Id, (o, p) => o);

            if (shipStatus.HasValue)
                query = query.Where(o => (int)o.ShipStatus == shipStatus.Value);

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(o => o.CreatedAt)
                .Skip((Math.Max(page, 1) - 1) * Math.Clamp(pageSize, 1, 100))
                .Take(Math.Clamp(pageSize, 1, 100))
                .ToListAsync(cancellationToken);
            return (items, total);
        }

        /// <inheritdoc/>
        public async Task<int> CountGiftReceiverSinceAsync(string phone, string address, DateTime sinceUtc,
            CancellationToken cancellationToken = default)
        {
            var byPhone = await _context.Set<ProductOrder>()
                .CountAsync(o => o.ReceiverPhone == phone && o.CreatedAt >= sinceUtc
                    && o.Status != ProductOrderStatus.Refunded, cancellationToken);
            var byAddress = await _context.Set<ProductOrder>()
                .CountAsync(o => o.ReceiverAddress == address && o.CreatedAt >= sinceUtc
                    && o.Status != ProductOrderStatus.Refunded, cancellationToken);
            return Math.Max(byPhone, byAddress);
        }

        /// <inheritdoc/>
        public Task<List<ProductOrder>> GetAutoConfirmableAsync(DateTime shippedBeforeUtc, int limit,
            CancellationToken cancellationToken = default)
        {
            return _context.Set<ProductOrder>()
                .Where(o => o.ShipStatus == ProductOrderShipStatus.Shipped
                    && o.ShippedAt != null && o.ShippedAt <= shippedBeforeUtc)
                .OrderBy(o => o.ShippedAt)
                .Take(limit)
                .ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task<List<ProductOrder>> GetEscrowGiftOrdersAsync(int limit, CancellationToken cancellationToken = default)
        {
            return _context.Set<ProductOrder>()
                .Where(o => (o.ShipStatus == ProductOrderShipStatus.ToShip || o.ShipStatus == ProductOrderShipStatus.Shipped)
                    && o.Status != ProductOrderStatus.Refunded)
                .OrderByDescending(o => o.CreatedAt)
                .Take(limit)
                .ToListAsync(cancellationToken);
        }
    }

    /// <summary>
    /// 权益持有仓储实现（v3.0.0）：购买后的生效凭据与次数余额。
    /// </summary>
    public class UserBenefitRepository : IUserBenefitRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>注入数据库上下文</summary>
        public UserBenefitRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <inheritdoc/>
        public async Task AddAsync(UserBenefit benefit, CancellationToken cancellationToken = default)
        {
            await _context.Set<UserBenefit>().AddAsync(benefit, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<List<UserBenefit>> GetActiveAsync(Guid userId, string? benefitType,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var query = _context.Set<UserBenefit>()
                .Where(b => b.UserId == userId && b.IsActive
                    && (b.EndAt == null || b.EndAt > now));
            if (!string.IsNullOrEmpty(benefitType))
                query = query.Where(b => b.BenefitType == benefitType);
            return query.OrderByDescending(b => b.CreatedAt).ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateAsync(UserBenefit benefit, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(benefit);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public async Task<(List<UserBenefit> Items, int Total)> GetByUserPagedAsync(Guid userId, int? status,
            int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var query = _context.Set<UserBenefit>().Where(b => b.UserId == userId && b.IsActive);

            // 状态过滤按惰性判定：EndAt 到期即视为已过期，不依赖后台任务落库
            if (status == 1)
                query = query.Where(b => b.Status == UserBenefitStatus.Active && (b.EndAt == null || b.EndAt > now));
            else if (status == 3)
                query = query.Where(b => b.Status == UserBenefitStatus.Expired || (b.EndAt != null && b.EndAt <= now));

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(b => b.CreatedAt)
                .Skip((Math.Max(page, 1) - 1) * Math.Clamp(pageSize, 1, 100))
                .Take(Math.Clamp(pageSize, 1, 100))
                .ToListAsync(cancellationToken);
            return (items, total);
        }
    }

    /// <summary>
    /// 货架投影仓储实现（v3.0.0）：商城与订单只读本表。
    /// </summary>
    public class OfferRepository : IOfferRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>注入数据库上下文</summary>
        public OfferRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <inheritdoc/>
        public async Task<(List<Offer> Items, int Total)> GetPagedAsync(int? kind, int? sellerType,
            string? keyword, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<Offer>().Where(o => o.Sellable && o.IsActive);
            if (kind.HasValue) query = query.Where(o => (int)o.Kind == kind.Value);
            if (sellerType.HasValue) query = query.Where(o => (int)o.SellerType == sellerType.Value);
            // v3.0.0 统一搜索：按标题模糊匹配，覆盖轴承型号与商品名称
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var kw = $"%{keyword.Trim()}%";
                query = query.Where(o => EF.Functions.ILike(o.Title, kw));
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(o => o.SortWeight)
                .ThenByDescending(o => o.SourceUpdatedAt)
                .Skip((Math.Max(page, 1) - 1) * Math.Clamp(pageSize, 1, 100))
                .Take(Math.Clamp(pageSize, 1, 100))
                .ToListAsync(cancellationToken);
            return (items, total);
        }

        /// <inheritdoc/>
        public Task<Offer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Set<Offer>().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<Offer?> GetBySourceAsync(int sourceType, Guid sourceId, CancellationToken cancellationToken = default)
        {
            return _context.Set<Offer>()
                .FirstOrDefaultAsync(o => (int)o.SourceType == sourceType && o.SourceId == sourceId, cancellationToken);
        }

        /// <inheritdoc/>
        public async Task AddAsync(Offer offer, CancellationToken cancellationToken = default)
        {
            await _context.Set<Offer>().AddAsync(offer, cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateAsync(Offer offer, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(offer);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public async Task<int> ClearAsync(CancellationToken cancellationToken = default)
        {
            return await _context.Set<Offer>().ExecuteDeleteAsync(cancellationToken);
        }
    }
}