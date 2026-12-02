using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Services
{
    /// <summary>
    /// 评价系统运行参数（v1.0.1）：来自 SystemConfigs 的 Review.* 键。
    /// </summary>
    /// <param name="Enabled">总开关</param>
    /// <param name="ModerationMode">auto 机审即发 / manual 全审</param>
    /// <param name="WindowDays">首次谈成后可评价天数</param>
    /// <param name="MinCountForAverage">展示平均分所需最少条数</param>
    /// <param name="MaxContentLength">正文上限</param>
    /// <param name="AllowAnonymous">是否允许匿名</param>
    /// <param name="ReportHideThreshold">举报达此次数自动转待审</param>
    /// <param name="ViolationScoreThreshold">L1 高危词命中累计达此次数暂停评价能力</param>
    /// <param name="ViolationSuspendDays">暂停判定与持续的滚动窗口天数</param>
    public record ReviewOptions(
        bool Enabled,
        string ModerationMode,
        int WindowDays,
        int MinCountForAverage,
        int MaxContentLength,
        bool AllowAnonymous,
        int ReportHideThreshold,
        int ViolationScoreThreshold,
        int ViolationSuspendDays);

    /// <summary>
    /// 评价参数读取器（v1.0.1）：集中解析 Review.* 配置并兜底默认值。
    /// 进程内缓存 1 分钟——配置变更频率极低，且避免每次提交都打配置表。
    /// </summary>
    public class ReviewSettings
    {
        /// <summary>正文列的兜底上限（与 TradeReviews.Content 列长一致）</summary>
        public const int MaxContentLengthCeiling = 2000;

        /// <summary>进程内缓存（多实例各自缓存，靠 TTL 兜底）</summary>
        private static volatile ReviewOptions? _cached;

        /// <summary>缓存时刻</summary>
        private static DateTime _cachedAt = DateTime.MinValue;

        /// <summary>加载互斥锁</summary>
        private static readonly SemaphoreSlim CacheLock = new(1, 1);

        private readonly ISystemConfigRepository _configRepository;

        /// <summary>注入配置仓储</summary>
        public ReviewSettings(ISystemConfigRepository configRepository) => _configRepository = configRepository;

        /// <summary>读取当前评价参数（缓存 1 分钟）</summary>
        public async Task<ReviewOptions> GetAsync(CancellationToken cancellationToken = default)
        {
            var cached = _cached;
            if (cached is not null && DateTime.UtcNow - _cachedAt < TimeSpan.FromMinutes(1))
            {
                return cached;
            }

            await CacheLock.WaitAsync(cancellationToken);
            try
            {
                cached = _cached;
                if (cached is not null && DateTime.UtcNow - _cachedAt < TimeSpan.FromMinutes(1))
                {
                    return cached;
                }

                var options = new ReviewOptions(
                    await _configRepository.GetValueAsync("Review.Enabled", true, cancellationToken),
                    (await _configRepository.GetValueAsync("Review.ModerationMode", "auto", cancellationToken) ?? "auto").Trim().ToLowerInvariant(),
                    await _configRepository.GetValueAsync("Review.WindowDays", 30, cancellationToken),
                    await _configRepository.GetValueAsync("Review.MinCountForAverage", 3, cancellationToken),
                    // 列长是兜底：配置被调大也不能超过列上限，否则提交通过校验却在存库时炸
                    Math.Clamp(await _configRepository.GetValueAsync("Review.MaxContentLength", 500, cancellationToken), 1, MaxContentLengthCeiling),
                    await _configRepository.GetValueAsync("Review.AllowAnonymous", true, cancellationToken),
                    await _configRepository.GetValueAsync("Review.ReportHideThreshold", 3, cancellationToken),
                    await _configRepository.GetValueAsync("Review.ViolationScoreThreshold", 3, cancellationToken),
                    await _configRepository.GetValueAsync("Review.ViolationSuspendDays", 7, cancellationToken));

                _cached = options;
                _cachedAt = DateTime.UtcNow;
                return options;
            }
            finally
            {
                CacheLock.Release();
            }
        }
    }
}