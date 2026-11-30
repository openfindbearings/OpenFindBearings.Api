using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using OpenFindBearings.Domain.Aggregates;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Services;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Domain.Specifications;
using OpenFindBearings.Infrastructure.Persistence.Data;
using OpenFindBearings.Infrastructure.Persistence.Extensions;
using MerchantStatus = OpenFindBearings.Domain.Enums.MerchantStatus;

namespace OpenFindBearings.Infrastructure.Persistence.Repositories
{
    public class MerchantRepository : IMerchantRepository
    {
        private readonly ApplicationDbContext _context;

        public MerchantRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Merchant?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return await _context.Merchants
                .Include(m => m.MerchantBearings)
                .FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        }

        // 改动说明：移除 GetByUserIdAsync（依赖已废弃的 Merchant.Staff / User.MerchantId 单值关系）；
        //   按用户定位商户统一走成员表（GetMerchantByUserId 查询处理器），全项目此方法零调用者

        /// <summary>
        /// 商家搜索
        /// </summary>
        public async Task<PagedResult<Merchant>> SearchAsync(MerchantSearchParams searchParams, CancellationToken cancellationToken = default)
        {
            if (searchParams.Page < 1) searchParams.Page = 1;
            if (searchParams.PageSize < 1) searchParams.PageSize = 20;
            if (searchParams.PageSize > 100) searchParams.PageSize = 100;

            var query = _context.Merchants.AsNoTracking();

            if (searchParams.IsActive.HasValue)
                query = query.Where(m => m.IsActive == searchParams.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(searchParams.Keyword))
            {
                // 改动说明（2026-11-20 拼音检索）：除中文子串外，同时匹配预计算的全拼 /
                //   首字母 / 模糊归一全拼；检索键存小写，输入先按同一口径归一
                var normalized = PinyinSearchText.NormalizeQuery(searchParams.Keyword);
                query = query.Where(m =>
                    m.Name.Contains(searchParams.Keyword) ||
                    (m.CompanyName != null && m.CompanyName.Contains(searchParams.Keyword)) ||
                    (m.SearchPinyin != null && m.SearchPinyin.Contains(normalized)) ||
                    (m.SearchInitials != null && m.SearchInitials.Contains(normalized)) ||
                    (m.SearchPinyinFuzzy != null && m.SearchPinyinFuzzy.Contains(normalized)));
            }

            if (searchParams.Type.HasValue)
                query = query.Where(m => m.Type == searchParams.Type);

            if (!string.IsNullOrWhiteSpace(searchParams.City))
                query = query.Where(m =>
                    m.Contact.Address != null &&
                    m.Contact.Address.Contains(searchParams.City));

            // 改动说明（v2.22.5）：认证筛选改为双向过滤——true 仅已认证、false 仅未认证。
            //   原实现只在 true 时过滤，传 false 等于不过滤，导致 Admin「未认证」页签混入已认证商家。
            if (searchParams.VerifiedOnly.HasValue)
                query = query.Where(m => m.IsVerified == searchParams.VerifiedOnly.Value);

            if (searchParams.Status.HasValue)
                query = query.Where(m => m.Status == searchParams.Status.Value);
            else
                // 修复 B6：默认排除提名草稿（Draft）商户——资料不全、未提交审核，
                // 不应泄露到 C 端搜索与 Admin 入驻审核列表；显式按状态过滤时不受影响
                query = query.Where(m => m.Status != MerchantStatus.Draft);

            if (searchParams.ExcludeInternet == true)
                query = query.Where(m =>
                    m.DataSource == null ||
                    m.DataSource.SourceType != Domain.Enums.DataSourceType.Internet);

            // 改动说明（v1.50.0 商家注册时间筛选）：按注册时间区间过滤（下限含、上限不含）
            if (searchParams.RegisteredFromUtc.HasValue)
                query = query.Where(m => m.CreatedAt >= searchParams.RegisteredFromUtc.Value);
            if (searchParams.RegisteredToUtc.HasValue)
                query = query.Where(m => m.CreatedAt < searchParams.RegisteredToUtc.Value);

            // 改动说明（v1.50.0 入驻时间筛选）：按入驻生效时间区间过滤（OnboardedAt，下限含、上限不含）
            if (searchParams.OnboardedFromUtc.HasValue)
                query = query.Where(m => m.OnboardedAt != null && m.OnboardedAt >= searchParams.OnboardedFromUtc.Value);
            if (searchParams.OnboardedToUtc.HasValue)
                query = query.Where(m => m.OnboardedAt != null && m.OnboardedAt < searchParams.OnboardedToUtc.Value);

            // 改动说明（v1.50.0 来源筛选）：true=仅互联网来源；false=仅非互联网来源（含无来源记录）
            if (searchParams.InternetSource.HasValue)
            {
                query = searchParams.InternetSource.Value
                    ? query.Where(m => m.DataSource != null && m.DataSource.SourceType == Domain.Enums.DataSourceType.Internet)
                    : query.Where(m => m.DataSource == null || m.DataSource.SourceType != Domain.Enums.DataSourceType.Internet);
            }

            var totalCount = await query.CountAsync(cancellationToken);

            // 改动说明（v2.15.0 搜索权重批次）：主排序由"已认证优先（IsVerified）"升级为"商家等级序数优先"——
            // 等级序数（Registered→Bronze→Silver→Gold）以认证为门槛并叠加在售供给与计分撮合质量，认证商家自然靠前；
            // 改动说明（v2.15.0 搜索权重批次；v2.18.0 卡级重构收敛）：排序按卡级序数优先——
            // 卡级已内含认证门槛与在售/撮合质量；枚举数值现已单调，SQL 侧直接按数值排序
            // （与 Domain.MerchantGradeExtensions.Rank 同口径，无需再写三元 CASE 映射）
            Expression<Func<Merchant, int>> gradeRank = m => (int)m.Grade;

            var desc = searchParams.SortOrder?.ToLower() == "desc";
            var ordered = (searchParams.SortBy?.ToLower()) switch
            {
                "name" => desc
                    ? query.OrderByDescending(gradeRank).ThenByDescending(m => m.Name)
                    : query.OrderByDescending(gradeRank).ThenBy(m => m.Name),
                "productcount" => desc
                    ? query.OrderByDescending(gradeRank).ThenBy(m => m.ProductCount)
                    : query.OrderByDescending(gradeRank).ThenByDescending(m => m.ProductCount),
                // 改动说明（v1.50.0）：按注册时间排序走纯时间序（不再叠加等级优先），供"最新注册"名单消费
                "registeredat" => desc
                    ? query.OrderByDescending(m => m.CreatedAt)
                    : query.OrderBy(m => m.CreatedAt),
                // 改动说明（v1.50.0）：按入驻时间排序（OnboardedAt 为空的行自然排在末位）
                "onboardedat" => desc
                    ? query.OrderByDescending(m => m.OnboardedAt)
                    : query.OrderBy(m => m.OnboardedAt),
                _ => query.OrderByDescending(gradeRank).ThenBy(m => m.Name)
            };

            var items = await ordered
                .Skip((searchParams.Page - 1) * searchParams.PageSize)
                .Take(searchParams.PageSize)
                .ToListAsync(cancellationToken);

            return new PagedResult<Merchant>
            {
                Items = items,
                TotalCount = totalCount,
                Page = searchParams.Page,
                PageSize = searchParams.PageSize
            };
        }

        /// <summary>
        /// 入驻发现搜索（v2.9.0 由"仅可认领池"升级为全量匹配）：返回关键词命中的非草稿商户
        /// （含已入驻/审核中/已认证），认领可行性判定（无成员/无提名锁定）由查询处理器计算，
        /// 让用户在搜索阶段就看到"已被入驻"，避免重复新建
        /// </summary>
        public async Task<PagedResult<Merchant>> GetDiscoverableAsync(string? keyword, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;
            if (pageSize > 100) pageSize = 100;

            // 改动说明：只排除草稿（Draft 对搜索不可见）；是否可认领的三条件
            //   （未认证/无在职成员/无进行中提名）移到 handler 逐条计算并回传标记
            var query = _context.Merchants.AsNoTracking()
                .Where(m => m.Status != MerchantStatus.Draft);

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                // 改动说明（2026-11-20 拼音检索）：认领/发现搜索同样支持全拼、首字母与模糊拼音
                var normalized = PinyinSearchText.NormalizeQuery(keyword);
                query = query.Where(m =>
                    m.Name.Contains(keyword) ||
                    (m.CompanyName != null && m.CompanyName.Contains(keyword)) ||
                    (m.SearchPinyin != null && m.SearchPinyin.Contains(normalized)) ||
                    (m.SearchInitials != null && m.SearchInitials.Contains(normalized)) ||
                    (m.SearchPinyinFuzzy != null && m.SearchPinyinFuzzy.Contains(normalized)));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var items = await query
                .OrderBy(m => m.Name)
                .Skip((Math.Max(page, 1) - 1) * Math.Clamp(pageSize, 1, 100))
                .Take(Math.Clamp(pageSize, 1, 100))
                .ToListAsync(cancellationToken);

            return new PagedResult<Merchant>
            {
                Items = items,
                TotalCount = totalCount,
                Page = page,
                PageSize = pageSize
            };
        }

        // 检查名称是否存在
        public async Task<bool> ExistsByNameAsync(string name, CancellationToken cancellationToken = default)
        {
            return await _context.Merchants
                .AnyAsync(m => m.Name == name, cancellationToken);
        }

        // 根据名称精确获取商家
        // 修复 B6：排除提名草稿（Draft）商户——互联网数据按名称匹配合并时不得覆盖未生效的草稿资料
        public async Task<Merchant?> GetByNameAsync(string name, CancellationToken cancellationToken = default)
        {
            return await _context.Merchants
                .FirstOrDefaultAsync(m => m.Name == name && m.Status != MerchantStatus.Draft, cancellationToken);
        }

        // 根据统一社会信用代码精确获取非草稿商家（入驻查重用，代码优先于名称，草稿不计）
        public async Task<Merchant?> GetByCreditCodeAsync(string creditCode, CancellationToken cancellationToken = default)
        {
            return await _context.Merchants
                .FirstOrDefaultAsync(
                    m => m.UnifiedSocialCreditCode == creditCode && m.Status != MerchantStatus.Draft,
                    cancellationToken);
        }

        // 获取总数
        // 修复 B6：统计口径排除提名草稿（Draft），Admin 仪表盘商户总数只含已提交/生效商户
        public async Task<int> GetTotalCountAsync(CancellationToken cancellationToken = default)
        {
            return await _context.Merchants.CountAsync(m => m.Status != MerchantStatus.Draft, cancellationToken);
        }

        public async Task AddAsync(Merchant merchant, CancellationToken cancellationToken = default)
        {
            await _context.Merchants.AddAsync(merchant, cancellationToken);
            
        }

        /// <inheritdoc/>
        public async Task<int> GetInternetAddedCountSinceAsync(DateTime since, CancellationToken cancellationToken = default)
        {
            // 改动说明（v1.50.0 来源拆分统计）：互联网新增 = DataSource.SourceType 为 Internet（爬虫/Sync），
            //   CreatedAt >= since；口径与"总数"一致（IsActive、排除提名草稿）
            return await _context.Merchants
                .Where(m => m.IsActive && m.Status != MerchantStatus.Draft
                    && m.DataSource != null && m.DataSource.SourceType == Domain.Enums.DataSourceType.Internet
                    && m.CreatedAt >= since)
                .CountAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<int> GetOnboardedCountSinceAsync(DateTime since, CancellationToken cancellationToken = default)
        {
            // 改动说明（v1.50.0 入驻统计）：入驻新增 = OnboardedAt >= since；
            //   因认领的是既有（互联网）行、CreatedAt 为老时间，只有本口径能正确计入"本周完成的认领"
            return await _context.Merchants
                .Where(m => m.IsActive && m.Status != MerchantStatus.Draft
                    && m.OnboardedAt != null && m.OnboardedAt >= since)
                .CountAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<int> GetOnboardedCountAsync(CancellationToken cancellationToken = default)
        {
            return await _context.Merchants
                .Where(m => m.IsActive && m.Status != MerchantStatus.Draft && m.OnboardedAt != null)
                .CountAsync(cancellationToken);
        }

        public async Task<int> GetVerifiedCountAsync(CancellationToken cancellationToken = default)
        {
            return await _context.Merchants
                .Where(m => m.IsActive && m.IsVerified)
                .CountAsync(cancellationToken);
        }

        public async Task<int> GetPendingApplicationCountAsync(CancellationToken cancellationToken = default)
        {
            return await _context.Merchants
                .Where(m => m.IsActive &&
                            m.Status == MerchantStatus.Pending &&
                            (m.DataSource == null || m.DataSource.SourceType != Domain.Enums.DataSourceType.Internet))
                .CountAsync(cancellationToken);
        }

        public async Task<Dictionary<MerchantType, int>> GetTypeDistributionAsync(CancellationToken cancellationToken = default)
        {
            // 修复 B6：类型分布统计排除提名草稿（Draft）
            return await _context.Merchants
                .Where(m => m.IsActive && m.Status != MerchantStatus.Draft)
                .GroupBy(m => m.Type)
                .Select(g => new { Type = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Type, x => x.Count, cancellationToken);
        }

        public async Task UpdateAsync(Merchant merchant, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(merchant);
        }

        public async Task<Merchant?> GetByIdIgnoringFilterAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return await _context.Merchants
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        }

        public async Task RemoveAsync(Merchant merchant, CancellationToken cancellationToken = default)
        {
            _context.Merchants.Remove(merchant);
        }

        /// <inheritdoc/>
        public async Task<List<Guid>> GetActiveIdsAsync(CancellationToken cancellationToken = default)
        {
            // v2.6.0 集体任务结算：Active 商户全集（原型规模小，逐商户判定可接受）
            return await _context.Merchants
                .Where(m => m.Status == Domain.Enums.MerchantStatus.Active && m.IsActive)
                .Select(m => m.Id)
                .ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<List<Merchant>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
        {
            // v2.6.0 商家排行榜：榜单行需要商户名与等级展示，批量一次取回
            var idList = ids as Guid[] ?? ids.ToArray();
            if (idList.Length == 0) return new List<Merchant>();
            return await _context.Merchants
                .Where(m => idList.Contains(m.Id))
                .ToListAsync(cancellationToken);
        }
    }
}
