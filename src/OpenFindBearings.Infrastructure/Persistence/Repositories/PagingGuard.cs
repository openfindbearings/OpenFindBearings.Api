namespace OpenFindBearings.Infrastructure.Persistence.Repositories
{
    /// <summary>
    /// 分页参数兜底（2026-11-29 修复）。
    /// 背景：多处仓储把 page/pageSize 原样塞进 Skip/Take，客户端传 page=0 或 pageSize=-1 时
    /// PostgreSQL 会直接报「OFFSET/LIMIT must not be negative」→ 500；超大 pageSize 还能拖垮查询。
    /// 统一入口：page 最小 1，pageSize 落在 [1, 100]。
    /// </summary>
    public static class PagingGuard
    {
        /// <summary>单页上限（与各端点公开文档一致）</summary>
        public const int MaxPageSize = 100;

        /// <summary>把任意输入规整为合法分页参数</summary>
        public static (int Page, int PageSize) Normalize(int page, int pageSize)
        {
            var safePage = page < 1 ? 1 : page;
            var safeSize = pageSize < 1 ? 20 : (pageSize > MaxPageSize ? MaxPageSize : pageSize);
            return (safePage, safeSize);
        }
    }
}