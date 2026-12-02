using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Services.ContentModeration
{
    /// <summary>
    /// 内容审核结论（v1.0.0 评价系统）
    /// </summary>
    /// <param name="Rejected">是否直接拒绝（L1 高危命中）</param>
    /// <param name="HitLevel">命中的最高级别，未命中为 null</param>
    /// <param name="HitRule">命中的词条或规则标识</param>
    /// <param name="SanitizedContent">脱敏后的正文（入库与展示都用这一份）</param>
    /// <param name="MaskedFields">被脱敏的字段类型（phone/email/url/qq/wechat/landline）</param>
    public record ModerationOutcome(
        bool Rejected,
        SensitiveWordLevel? HitLevel,
        string? HitRule,
        string SanitizedContent,
        IReadOnlyList<string> MaskedFields);

    /// <summary>
    /// 内容审核器（v1.0.0 评价系统）：评价正文的机审入口。
    /// 流程：脱敏（联系方式与站外导流）-> 归一化 -> 三级敏感词匹配。
    /// </summary>
    public interface IContentModerator
    {
        /// <summary>检查一段正文，返回是否拒绝、命中级別与脱敏结果</summary>
        Task<ModerationOutcome> CheckAsync(string? content, CancellationToken cancellationToken = default);

        /// <summary>使词库缓存失效（词库变更后由管理端调用）</summary>
        void InvalidateWordCache();
    }

    /// <summary>
    /// 内容审核器默认实现：词库来自 SensitiveWords 表，编译为三级合并正则后缓存 5 分钟。
    /// 用合并正则而非逐词 Contains，避免词条增多后每次判定退化为 O(词数 × 文本长度)。
    /// </summary>
    public class ContentModerator : IContentModerator
    {
        /// <summary>词库缓存键</summary>
        public const string WordCacheKey = "review:sensitive-word-patterns";

        /// <summary>词库缓存有效期（分钟）</summary>
        private const int CacheMinutes = 5;

        /// <summary>单次正则匹配超时（毫秒），防止恶意构造导致的回溯爆炸</summary>
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

        /// <summary>联系方式与站外导流的脱敏规则（代码内置，误改即漏拦，故不做成配置）</summary>
        private static readonly (string Field, Regex Pattern)[] MaskRules =
        [
            ("url", new Regex(@"https?://\S+|www\.[\w.-]+", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout)),
            ("email", new Regex(@"[\w.+-]+@[\w-]+\.[\w.-]+", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout)),
            ("wechat", new Regex(@"(?:微信|weixin|wx|vx|威信|薇信)\s*[:：]?\s*[A-Za-z0-9_-]{5,20}", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout)),
            ("qq", new Regex(@"(?:qq|扣扣|企鹅)\s*[:：]?\s*\d{5,12}", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout)),
            ("phone", new Regex(@"(\+?86[\s-]?)?1[3-9]\d[\s-]?\d{4}[\s-]?\d{4}", RegexOptions.Compiled, RegexTimeout)),
            ("landline", new Regex(@"0\d{2,3}[\s-]?\d{7,8}", RegexOptions.Compiled, RegexTimeout))
        ];

        /// <summary>进程内词库缓存（词库小、变更低频；多实例各自缓存，靠 TTL 兜底一致性）</summary>
        private static volatile IReadOnlyList<(SensitiveWordLevel Level, Regex Regex)>? _cachedPatterns;

        /// <summary>缓存加载时刻</summary>
        private static DateTime _cachedAt = DateTime.MinValue;

        /// <summary>缓存加载互斥锁，避免并发重复构建正则</summary>
        private static readonly SemaphoreSlim CacheLock = new(1, 1);

        private readonly ISensitiveWordRepository _wordRepository;
        private readonly ILogger<ContentModerator> _logger;

        /// <summary>注入词库仓储与日志</summary>
        public ContentModerator(ISensitiveWordRepository wordRepository, ILogger<ContentModerator> logger)
        {
            _wordRepository = wordRepository;
            _logger = logger;
        }

        /// <inheritdoc/>
        public async Task<ModerationOutcome> CheckAsync(string? content, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return new ModerationOutcome(false, null, null, string.Empty, Array.Empty<string>());
            }

            // 1. 先用原文归一化做敏感词匹配：脱敏会把"加微信 xxx"里的关键词一并替换掉，
            //    若先脱敏再匹配就会漏掉引流词命中（实测过该顺序缺陷，故匹配必须用原文）
            var normalized = Normalize(content);

            // 2. 再脱敏：联系方式与站外导流替换为 ***，并记录命中字段
            var maskedFields = new List<string>();
            var sanitized = content;
            try
            {
                foreach (var (field, pattern) in MaskRules)
                {
                    if (!pattern.IsMatch(sanitized)) continue;
                    sanitized = pattern.Replace(sanitized, "***");
                    maskedFields.Add(field);
                }

                // 3. 三级匹配：L1 优先，命中即判
                var patterns = await GetPatternsAsync(cancellationToken);
                foreach (var (level, regex) in patterns)
                {
                    var match = regex.Match(normalized);
                    if (!match.Success) continue;

                    var hit = match.Value;
                    _logger.LogInformation("内容审核命中敏感词: Level={Level} Word={Word}", level, hit);
                    return new ModerationOutcome(
                        level == SensitiveWordLevel.High,
                        level,
                        hit,
                        sanitized,
                        maskedFields);
                }
            }
            catch (RegexMatchTimeoutException ex)
            {
                // 改动说明（v1.0.1）：超时不能把提交打成 500；转人工待审，由审核介入判断
                _logger.LogWarning(ex, "内容审核正则匹配超时，转待审");
                return new ModerationOutcome(false, SensitiveWordLevel.Low, "regex-timeout", sanitized, maskedFields);
            }

            return new ModerationOutcome(false, null, null, sanitized, maskedFields);
        }

        /// <inheritdoc/>
        public void InvalidateWordCache() { _cachedPatterns = null; _cachedAt = DateTime.MinValue; }

        /// <summary>
        /// 读取三级合并正则（带缓存）。词库为空时返回空集合，等于不拦截，
        /// 此时由审核模式（manual）或人工审核兜底，部署方应尽快导入词库。
        /// </summary>
        private async Task<IReadOnlyList<(SensitiveWordLevel Level, Regex Regex)>> GetPatternsAsync(CancellationToken cancellationToken)
        {
            var cached = _cachedPatterns;
            if (cached is not null && DateTime.UtcNow - _cachedAt < TimeSpan.FromMinutes(CacheMinutes))
            {
                return cached;
            }

            await CacheLock.WaitAsync(cancellationToken);
            try
            {
                // 双检：等锁期间可能已被其他请求刷新
                cached = _cachedPatterns;
                if (cached is not null && DateTime.UtcNow - _cachedAt < TimeSpan.FromMinutes(CacheMinutes))
                {
                    return cached;
                }

                var words = await _wordRepository.GetEnabledAsync(cancellationToken);
                // 改动说明（v1.0.1）：合并正则过大影响编译与匹配，按级别顺序截断并告警
                const int maxWords = 5000;
                if (words.Count > maxWords)
                {
                    _logger.LogWarning("敏感词加载超过上限，已截断: Total={Total} Kept={Kept}", words.Count, maxWords);
                    words = words.Take(maxWords).ToList();
                }
                var result = new List<(SensitiveWordLevel, Regex)>();

                foreach (var group in words.GroupBy(w => w.Level).OrderBy(g => g.Key))
                {
                    var escaped = group
                        .Select(w => Regex.Escape(Normalize(w.Word)))
                        .Where(w => !string.IsNullOrEmpty(w))
                        .Distinct()
                        .ToList();
                    if (escaped.Count == 0) continue;

                    // 合并正则：一次扫描覆盖全部词条
                    var pattern = string.Join("|", escaped);
                    result.Add((group.Key, new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout)));
                }

                _cachedPatterns = result;
                _cachedAt = DateTime.UtcNow;
                return result;
            }
            finally
            {
                CacheLock.Release();
            }
        }

        /// <summary>
        /// 归一化：全角字符转半角，去掉空白、常见分隔符与标点，
        /// 使"加 微 信"、"加*微*信"与"加微信"等价。
        /// </summary>
        private static string Normalize(string input)
        {
            var sb = new StringBuilder(input.Length);
            foreach (var ch in input)
            {
                var c = ch;
                // 全角转半角
                if (c == '\u3000') c = ' ';
                else if (c >= '\uFF01' && c <= '\uFF5E') c = (char)(c - 0xFEE0);

                if (char.IsWhiteSpace(c)) continue;
                if (c is '\'' or '"' or '`' or '*' or '.' or ',' or '。' or '，' or '、' or '·' or '-' or '_' or '/' or '\\' or '|' or '_') continue;

                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}