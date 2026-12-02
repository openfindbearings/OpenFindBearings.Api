using Microsoft.EntityFrameworkCore;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Infrastructure.Persistence.Data;
using OpenFindBearings.Infrastructure.Persistence.Extensions;

namespace OpenFindBearings.Infrastructure.Persistence.Repositories
{
    /// <summary>
    /// 评价仓储实现（v1.0.0 评价系统）
    /// </summary>
    public class TradeReviewRepository : ITradeReviewRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>注入数据库上下文</summary>
        public TradeReviewRepository(ApplicationDbContext context) => _context = context;

        /// <inheritdoc/>
        public async Task AddAsync(TradeReview review, CancellationToken cancellationToken = default)
            => await _context.Set<TradeReview>().AddAsync(review, cancellationToken);

        /// <inheritdoc/>
        public Task<TradeReview?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => _context.Set<TradeReview>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        /// <inheritdoc/>
        public Task<TradeReview?> GetByDemandAsync(Guid demandId, ReviewDirection direction, CancellationToken cancellationToken = default)
            => _context.Set<TradeReview>().FirstOrDefaultAsync(r => r.DemandId == demandId && r.Direction == direction, cancellationToken);

        /// <inheritdoc/>
        public async Task<(List<TradeReview> Items, int Total)> GetPublishedPagedAsync(Guid merchantId, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<TradeReview>()
                .Where(r => r.MerchantId == merchantId && r.Status == ReviewStatus.Published);

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(r => r.PublishedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return (items, total);
        }

        /// <inheritdoc/>
        public async Task<(int Count, double? Average)> GetRatingSummaryAsync(Guid merchantId, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<TradeReview>()
                .Where(r => r.MerchantId == merchantId && r.Status == ReviewStatus.Published);

            var count = await query.CountAsync(cancellationToken);
            if (count == 0) return (0, null);

            var average = await query.AverageAsync(r => (double)r.Rating, cancellationToken);
            return (count, Math.Round(average, 2));
        }

        /// <inheritdoc/>
        public async Task<List<(string Tag, int Count)>> GetTopTagsAsync(Guid merchantId, int topN, CancellationToken cancellationToken = default)
        {
            // 标签存为 text[]，PostgreSQL 侧展开后聚合，避免把全部评价拉进内存
            var rows = await _context.Set<TradeReview>()
                .Where(r => r.MerchantId == merchantId && r.Status == ReviewStatus.Published)
                .SelectMany(r => r.Tags.Select(t => new { Tag = t }))
                .GroupBy(x => x.Tag)
                .Select(g => new { Tag = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .Take(topN)
                .ToListAsync(cancellationToken);

            return rows.Select(x => (x.Tag, x.Count)).ToList();
        }

        /// <inheritdoc/>
        public async Task<(List<TradeReview> Items, int Total)> GetByReviewerPagedAsync(Guid reviewerUserId, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<TradeReview>().Where(r => r.ReviewerUserId == reviewerUserId);
            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return (items, total);
        }

        /// <inheritdoc/>
        public async Task<(List<TradeReview> Items, int Total)> GetAdminPagedAsync(ReviewStatus? status, Guid? merchantId, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<TradeReview>().AsQueryable();
            if (status.HasValue) query = query.Where(r => r.Status == status.Value);
            if (merchantId.HasValue) query = query.Where(r => r.MerchantId == merchantId.Value);

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return (items, total);
        }

        /// <inheritdoc/>
        public Task UpdateAsync(TradeReview review, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(review);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public async Task<Dictionary<Guid, (int Count, double? Average)>> GetRatingSummaryBatchAsync(IEnumerable<Guid> merchantIds, CancellationToken cancellationToken = default)
        {
            var ids = merchantIds.Distinct().ToList();
            if (ids.Count == 0) return new Dictionary<Guid, (int Count, double? Average)>();

            var rows = await _context.Set<TradeReview>()
                .Where(r => ids.Contains(r.MerchantId) && r.Status == ReviewStatus.Published)
                .GroupBy(r => r.MerchantId)
                .Select(g => new { MerchantId = g.Key, Count = g.Count(), Average = g.Average(r => (double)r.Rating) })
                .ToListAsync(cancellationToken);

            return rows.ToDictionary(
                x => x.MerchantId,
                x => (x.Count, (double?)Math.Round(x.Average, 2)));
        }

        /// <inheritdoc/>
        public Task<List<TradeReview>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
        {
            var list = ids.Distinct().ToList();
            if (list.Count == 0) return Task.FromResult(new List<TradeReview>());
            return _context.Set<TradeReview>().Where(r => list.Contains(r.Id)).ToListAsync(cancellationToken);
        }
    }

    /// <summary>
    /// 评价举报仓储实现（v1.0.0 评价系统）
    /// </summary>
    public class ReviewReportRepository : IReviewReportRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>注入数据库上下文</summary>
        public ReviewReportRepository(ApplicationDbContext context) => _context = context;

        /// <inheritdoc/>
        public async Task AddAsync(ReviewReport report, CancellationToken cancellationToken = default)
            => await _context.Set<ReviewReport>().AddAsync(report, cancellationToken);

        /// <inheritdoc/>
        public Task<ReviewReport?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => _context.Set<ReviewReport>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        /// <inheritdoc/>
        public Task<bool> ExistsAsync(Guid reviewId, Guid reporterUserId, CancellationToken cancellationToken = default)
            => _context.Set<ReviewReport>().AnyAsync(r => r.ReviewId == reviewId && r.ReporterUserId == reporterUserId, cancellationToken);

        /// <inheritdoc/>
        public Task<int> CountPendingAsync(Guid reviewId, CancellationToken cancellationToken = default)
            => _context.Set<ReviewReport>().CountAsync(r => r.ReviewId == reviewId && r.Status == ReviewReportStatus.Pending, cancellationToken);

        /// <inheritdoc/>
        public async Task<(List<ReviewReport> Items, int Total)> GetPagedAsync(ReviewReportStatus? status, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<ReviewReport>().AsQueryable();
            if (status.HasValue) query = query.Where(r => r.Status == status.Value);

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return (items, total);
        }

        /// <inheritdoc/>
        public Task UpdateAsync(ReviewReport report, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(report);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// 敏感词仓储实现（v1.0.0 评价系统）
    /// </summary>
    public class SensitiveWordRepository : ISensitiveWordRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>注入数据库上下文</summary>
        public SensitiveWordRepository(ApplicationDbContext context) => _context = context;

        /// <inheritdoc/>
        public Task<List<SensitiveWord>> GetEnabledAsync(CancellationToken cancellationToken = default)
            => _context.Set<SensitiveWord>()
                .Where(w => w.IsEnabled)
                .OrderBy(w => w.Level)
                .ToListAsync(cancellationToken);

        /// <inheritdoc/>
        public Task<List<SensitiveWord>> GetAllAsync(CancellationToken cancellationToken = default)
            => _context.Set<SensitiveWord>().ToListAsync(cancellationToken);

        /// <inheritdoc/>
        public async Task<(List<SensitiveWord> Items, int Total)> GetPagedAsync(SensitiveWordLevel? level, string? keyword, bool? enabled, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _context.Set<SensitiveWord>().AsQueryable();
            if (level.HasValue) query = query.Where(w => w.Level == level.Value);
            if (enabled.HasValue) query = query.Where(w => w.IsEnabled == enabled.Value);
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var kw = keyword.Trim().ToLower();
                query = query.Where(w => w.Word.ToLower().Contains(kw));
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(w => w.Level)
                .ThenBy(w => w.Word)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return (items, total);
        }

        /// <inheritdoc/>
        public Task<SensitiveWord?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => _context.Set<SensitiveWord>().FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

        /// <inheritdoc/>
        public Task<SensitiveWord?> GetByWordAsync(string word, CancellationToken cancellationToken = default)
            // 改动说明（v1.0.1）：词库匹配忽略大小写，查重也必须忽略大小写，否则 ABC/abc 可并存
            => _context.Set<SensitiveWord>().FirstOrDefaultAsync(
                w => EF.Functions.ILike(w.Word, word), cancellationToken);

        /// <inheritdoc/>
        public async Task AddAsync(SensitiveWord word, CancellationToken cancellationToken = default)
            => await _context.Set<SensitiveWord>().AddAsync(word, cancellationToken);

        /// <inheritdoc/>
        public async Task AddRangeAsync(IEnumerable<SensitiveWord> words, CancellationToken cancellationToken = default)
            => await _context.Set<SensitiveWord>().AddRangeAsync(words, cancellationToken);

        /// <inheritdoc/>
        public Task UpdateAsync(SensitiveWord word, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(word);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// 评价违规命中仓储实现（v1.0.1）：只增不改，按用户与时间窗计数。
    /// </summary>
    public class ReviewViolationRepository : IReviewViolationRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>注入数据库上下文</summary>
        public ReviewViolationRepository(ApplicationDbContext context) => _context = context;

        /// <inheritdoc/>
        public async Task AddAsync(ReviewViolation violation, CancellationToken cancellationToken = default)
            => await _context.Set<ReviewViolation>().AddAsync(violation, cancellationToken);

        /// <inheritdoc/>
        public Task<int> CountSinceAsync(Guid userId, DateTime sinceUtc, CancellationToken cancellationToken = default)
            => _context.Set<ReviewViolation>()
                .CountAsync(v => v.UserId == userId && v.CreatedAt >= sinceUtc, cancellationToken);
    }
}