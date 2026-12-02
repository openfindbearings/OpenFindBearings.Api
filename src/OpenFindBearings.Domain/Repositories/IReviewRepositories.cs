using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Repositories
{
    /// <summary>
    /// 评价仓储（v1.0.0 评价系统）：提交、列表、聚合与待评价查询。
    /// </summary>
    public interface ITradeReviewRepository
    {
        /// <summary>新增评价</summary>
        Task AddAsync(TradeReview review, CancellationToken cancellationToken = default);

        /// <summary>按主键读取</summary>
        Task<TradeReview?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>按寻货单 + 方向读取（一单一评，判断是否已评）</summary>
        Task<TradeReview?> GetByDemandAsync(Guid demandId, ReviewDirection direction, CancellationToken cancellationToken = default);

        /// <summary>商家已发布评价分页（含总数）</summary>
        Task<(List<TradeReview> Items, int Total)> GetPublishedPagedAsync(Guid merchantId, int page, int pageSize, CancellationToken cancellationToken = default);

        /// <summary>商家评分聚合：已发布条数与平均分</summary>
        Task<(int Count, double? Average)> GetRatingSummaryAsync(Guid merchantId, CancellationToken cancellationToken = default);

        /// <summary>商家高频标签 TOP N（只统计已发布）</summary>
        Task<List<(string Tag, int Count)>> GetTopTagsAsync(Guid merchantId, int topN, CancellationToken cancellationToken = default);

        /// <summary>我提交的评价分页（含全部状态）</summary>
        Task<(List<TradeReview> Items, int Total)> GetByReviewerPagedAsync(Guid reviewerUserId, int page, int pageSize, CancellationToken cancellationToken = default);

        /// <summary>管理端评价分页（可按状态/商家过滤）</summary>
        Task<(List<TradeReview> Items, int Total)> GetAdminPagedAsync(ReviewStatus? status, Guid? merchantId, int page, int pageSize, CancellationToken cancellationToken = default);

        /// <summary>保存变更</summary>
        Task UpdateAsync(TradeReview review, CancellationToken cancellationToken = default);

        /// <summary>按商家批量取已发布评价（型号详情在售商家行评分用）</summary>
        Task<Dictionary<Guid, (int Count, double? Average)>> GetRatingSummaryBatchAsync(IEnumerable<Guid> merchantIds, CancellationToken cancellationToken = default);

        /// <summary>按主键批量读取（v1.0.1 举报队列避免逐条查询）</summary>
        Task<List<TradeReview>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 评价违规命中仓储（v1.0.1）：L1 高危词命中留痕与窗口计数。
    /// </summary>
    public interface IReviewViolationRepository
    {
        /// <summary>记录一次高危词命中</summary>
        Task AddAsync(ReviewViolation violation, CancellationToken cancellationToken = default);

        /// <summary>统计某用户在指定时刻之后的高危词命中次数</summary>
        Task<int> CountSinceAsync(Guid userId, DateTime sinceUtc, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 评价举报仓储（v1.0.0 评价系统）
    /// </summary>
    public interface IReviewReportRepository
    {
        /// <summary>新增举报</summary>
        Task AddAsync(ReviewReport report, CancellationToken cancellationToken = default);

        /// <summary>读取举报</summary>
        Task<ReviewReport?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>判断某用户是否已举报过该评价</summary>
        Task<bool> ExistsAsync(Guid reviewId, Guid reporterUserId, CancellationToken cancellationToken = default);

        /// <summary>某条评价的待处理举报数</summary>
        Task<int> CountPendingAsync(Guid reviewId, CancellationToken cancellationToken = default);

        /// <summary>举报分页（可按状态过滤）</summary>
        Task<(List<ReviewReport> Items, int Total)> GetPagedAsync(ReviewReportStatus? status, int page, int pageSize, CancellationToken cancellationToken = default);

        /// <summary>保存变更</summary>
        Task UpdateAsync(ReviewReport report, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// 敏感词仓储（v1.0.0 评价系统）：内容审核侧读全量启用词条，管理侧增删改查。
    /// </summary>
    public interface ISensitiveWordRepository
    {
        /// <summary>读取全部启用词条（审核匹配用，带缓存由上层负责）</summary>
        Task<List<SensitiveWord>> GetEnabledAsync(CancellationToken cancellationToken = default);

        /// <summary>读取全部词条（含停用，批量导入去重用，避免与唯一索引冲突）</summary>
        Task<List<SensitiveWord>> GetAllAsync(CancellationToken cancellationToken = default);

        /// <summary>分页查询（管理端）</summary>
        Task<(List<SensitiveWord> Items, int Total)> GetPagedAsync(SensitiveWordLevel? level, string? keyword, bool? enabled, int page, int pageSize, CancellationToken cancellationToken = default);

        /// <summary>按主键读取</summary>
        Task<SensitiveWord?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>按词条本体读取（唯一性校验）</summary>
        Task<SensitiveWord?> GetByWordAsync(string word, CancellationToken cancellationToken = default);

        /// <summary>新增词条</summary>
        Task AddAsync(SensitiveWord word, CancellationToken cancellationToken = default);

        /// <summary>批量新增（种子与导入）</summary>
        Task AddRangeAsync(IEnumerable<SensitiveWord> words, CancellationToken cancellationToken = default);

        /// <summary>保存变更</summary>
        Task UpdateAsync(SensitiveWord word, CancellationToken cancellationToken = default);
    }
}