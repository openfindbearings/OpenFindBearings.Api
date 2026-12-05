using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Infrastructure.Persistence.Data;

namespace OpenFindBearings.Infrastructure.Services
{
    /// <summary>
    /// 商城货架投影服务（v3.0.0）：把轴承商家报价与商品目录投影到 Offers 读模型。
    /// 审核通过、上下架、改价时调用单条同步；每日任务调用全量重建兜底，防止漏投影。
    /// </summary>
    public class OfferProjectionService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<OfferProjectionService> _logger;

        /// <summary>注入数据库上下文与日志</summary>
        public OfferProjectionService(ApplicationDbContext context, ILogger<OfferProjectionService> logger)
        {
            _context = context;
            _logger = logger;
        }

        /// <summary>
        /// 全量重建：清空后按当前写模型重新投影，用于每日兜底与数据修复。
        /// </summary>
        public async Task<int> RebuildAllAsync(CancellationToken cancellationToken = default)
        {
            await _context.Set<Offer>().ExecuteDeleteAsync(cancellationToken);

            var now = DateTime.UtcNow;
            var count = 0;

            // 轴承货源：未下架且审核通过
            var bearings = await _context.Set<MerchantBearing>()
                .Include(m => m.Bearing)
                .Where(m => m.IsActive
                    && m.SaleState != SaleState.OffShelf
                    && m.ReviewStatus == ListingReviewStatus.Approved)
                .ToListAsync(cancellationToken);

            foreach (var m in bearings)
            {
                var pinned = m.PinnedUntil.HasValue && m.PinnedUntil.Value > now;
                var offer = Offer.Create(
                    OfferSourceType.Bearing, m.Id, OfferSellerType.Merchant, OfferKind.Bearing,
                    m.Bearing?.PartNumber ?? "未命名型号",
                    m.ImageUrls is { Length: > 0 } ? m.ImageUrls[0] : m.Bearing?.Image2DUrl,
                    ProductPriceMode.Cash, m.NumericPrice, null, null, null,
                    true, pinned ? 0 : 100, m.UpdatedAt ?? m.CreatedAt);
                await _context.Set<Offer>().AddAsync(offer, cancellationToken);
                count++;
            }

            // 通用商品：上架且（平台商品或已审核商家商品）
            var products = await _context.Set<Product>()
                .Where(p => p.Enabled && p.IsActive
                    && (p.OwnerMerchantId == null || p.AuditState == ProductAuditState.Approved))
                .ToListAsync(cancellationToken);

            foreach (var p in products)
            {
                var kind = p.Kind == ProductKind.Physical ? OfferKind.Physical : OfferKind.Service;
                var seller = p.IssuerType == ProductIssuerType.Platform
                    ? OfferSellerType.Platform : OfferSellerType.Merchant;
                // 排序分层：实物商品 1000+排序、服务权益 2000+排序，同层按商品 SortOrder 升序
                var weight = kind == OfferKind.Physical ? 1000 + p.SortOrder : 2000 + p.SortOrder;
                var stock = p.Stock < 0 ? (int?)null : Math.Max(p.Stock - p.SoldCount, 0);

                var offer = Offer.Create(
                    OfferSourceType.Product, p.Id, seller, kind, p.Name, p.Icon,
                    p.PriceMode, p.CashPrice, p.PointsPrice, p.PointsDeductCap, stock,
                    p.IsSellable, weight, p.UpdatedAt ?? p.CreatedAt);
                await _context.Set<Offer>().AddAsync(offer, cancellationToken);
                count++;
            }

            await _context.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("货架投影全量重建完成，共 {Count} 条", count);
            return count;
        }

        /// <summary>
        /// 单条同步轴承货源：来源不可售时标记下架，否则新建或更新投影。
        /// </summary>
        public async Task SyncBearingAsync(Guid merchantBearingId, CancellationToken cancellationToken = default)
        {
            var m = await _context.Set<MerchantBearing>()
                .Include(x => x.Bearing)
                .FirstOrDefaultAsync(x => x.Id == merchantBearingId, cancellationToken);
            if (m == null) return;

            var sellable = m.IsActive
                && m.SaleState != SaleState.OffShelf
                && m.ReviewStatus == ListingReviewStatus.Approved;
            var existing = await _context.Set<Offer>()
                .FirstOrDefaultAsync(o => o.SourceType == OfferSourceType.Bearing && o.SourceId == merchantBearingId,
                    cancellationToken);

            if (!sellable)
            {
                if (existing != null) { existing.MarkUnsellable(); await _context.SaveChangesAsync(cancellationToken); }
                return;
            }

            var pinned = m.PinnedUntil.HasValue && m.PinnedUntil.Value > DateTime.UtcNow;
            var title = m.Bearing?.PartNumber ?? "未命名型号";
            var cover = m.ImageUrls is { Length: > 0 } ? m.ImageUrls[0] : m.Bearing?.Image2DUrl;

            if (existing == null)
            {
                var offer = Offer.Create(OfferSourceType.Bearing, m.Id, OfferSellerType.Merchant, OfferKind.Bearing,
                    title, cover, ProductPriceMode.Cash, m.NumericPrice, null, null, null,
                    true, pinned ? 0 : 100, m.UpdatedAt ?? m.CreatedAt);
                await _context.Set<Offer>().AddAsync(offer, cancellationToken);
            }
            else
            {
                existing.Sync(OfferSourceType.Bearing, m.Id, OfferSellerType.Merchant, OfferKind.Bearing,
                    title, cover, ProductPriceMode.Cash, m.NumericPrice, null, null, null,
                    true, pinned ? 0 : 100, m.UpdatedAt ?? m.CreatedAt);
            }
            await _context.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// 单条同步商品：下架/驳回时标记不可售，否则新建或更新投影。
        /// </summary>
        public async Task SyncProductAsync(Guid productId, CancellationToken cancellationToken = default)
        {
            var p = await _context.Set<Product>().FirstOrDefaultAsync(x => x.Id == productId, cancellationToken);
            if (p == null) return;

            var existing = await _context.Set<Offer>()
                .FirstOrDefaultAsync(o => o.SourceType == OfferSourceType.Product && o.SourceId == productId,
                    cancellationToken);

            if (!p.IsSellable)
            {
                if (existing != null) { existing.MarkUnsellable(); await _context.SaveChangesAsync(cancellationToken); }
                return;
            }

            var kind = p.Kind == ProductKind.Physical ? OfferKind.Physical : OfferKind.Service;
            var seller = p.IssuerType == ProductIssuerType.Platform
                ? OfferSellerType.Platform : OfferSellerType.Merchant;
            // 排序分层：实物商品 1000+排序、服务权益 2000+排序，同层按商品 SortOrder 升序
                var weight = kind == OfferKind.Physical ? 1000 + p.SortOrder : 2000 + p.SortOrder;
            var stock = p.Stock < 0 ? (int?)null : Math.Max(p.Stock - p.SoldCount, 0);

            if (existing == null)
            {
                var offer = Offer.Create(OfferSourceType.Product, p.Id, seller, kind, p.Name, p.Icon,
                    p.PriceMode, p.CashPrice, p.PointsPrice, p.PointsDeductCap, stock,
                    true, weight, p.UpdatedAt ?? p.CreatedAt);
                await _context.Set<Offer>().AddAsync(offer, cancellationToken);
            }
            else
            {
                existing.Sync(OfferSourceType.Product, p.Id, seller, kind, p.Name, p.Icon,
                    p.PriceMode, p.CashPrice, p.PointsPrice, p.PointsDeductCap, stock,
                    true, weight, p.UpdatedAt ?? p.CreatedAt);
            }
            await _context.SaveChangesAsync(cancellationToken);
        }

        /// <summary>来源删除时移除投影</summary>
        public async Task RemoveAsync(OfferSourceType sourceType, Guid sourceId, CancellationToken cancellationToken = default)
        {
            var existing = await _context.Set<Offer>()
                .FirstOrDefaultAsync(o => o.SourceType == sourceType && o.SourceId == sourceId, cancellationToken);
            if (existing == null) return;
            _context.Set<Offer>().Remove(existing);
            await _context.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// 增量对账（v3.0.0）：降级过期置顶、补偿来源已更新但投影滞后的记录。
        /// 覆盖爬虫/批量导入等不经过商城写端点的路径，由后台任务每 30 分钟执行一次。
        /// </summary>
        public async Task<int> ReconcileAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var changed = 0;

            // 1) 过期置顶降级：投影仍是置顶权重但来源 PinnedUntil 已过期
            var pinnedIds = await _context.Set<Offer>()
                .Where(o => o.SourceType == OfferSourceType.Bearing && o.SortWeight == 0)
                .Select(o => o.SourceId)
                .ToListAsync(cancellationToken);

            foreach (var id in pinnedIds)
            {
                var until = await _context.Set<MerchantBearing>()
                    .Where(m => m.Id == id)
                    .Select(m => m.PinnedUntil)
                    .FirstOrDefaultAsync(cancellationToken);
                if (!until.HasValue || until.Value <= now)
                {
                    await SyncBearingAsync(id, cancellationToken);
                    changed++;
                }
            }

            // 2) 轴承来源更新但投影滞后（爬虫/批量导入/后台任务写入）
            var staleBearings = await _context.Set<MerchantBearing>()
                .Where(m => m.IsActive)
                .Where(m => !_context.Set<Offer>().Any(o =>
                    o.SourceType == OfferSourceType.Bearing
                    && o.SourceId == m.Id
                    && o.SourceUpdatedAt >= (m.UpdatedAt ?? m.CreatedAt)))
                .Select(m => m.Id)
                .Take(500)
                .ToListAsync(cancellationToken);

            foreach (var id in staleBearings)
            {
                await SyncBearingAsync(id, cancellationToken);
                changed++;
            }

            // 3) 商品来源更新但投影滞后
            var staleProducts = await _context.Set<Product>()
                .Where(p => p.IsActive)
                .Where(p => !_context.Set<Offer>().Any(o =>
                    o.SourceType == OfferSourceType.Product
                    && o.SourceId == p.Id
                    && o.SourceUpdatedAt >= (p.UpdatedAt ?? p.CreatedAt)))
                .Select(p => p.Id)
                .Take(500)
                .ToListAsync(cancellationToken);

            foreach (var id in staleProducts)
            {
                await SyncProductAsync(id, cancellationToken);
                changed++;
            }

            if (changed > 0)
                _logger.LogInformation("货架投影增量对账完成，更新 {Count} 条", changed);
            return changed;
        }
    }
}