using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Infrastructure.Persistence.Data
{
    /// <summary>
    /// 敏感词词库种子（v1.0.0 评价系统）。
    /// 设计说明：代码仓只内置"广告引流与辱骂"这类不含违规内容的基础词条，
    /// 用于验证匹配链路与出厂演示；涉政、暴恐、色情、违禁、赌博诈骗等分类
    /// 由部署方按所在地法规导入（Admin 批量导入或 SQL 脚本），不写入代码仓。
    /// 这既是内容治理的常规做法，也避免仓库携带不适宜公开传播的词表。
    /// </summary>
    public static partial class SeedData
    {
        /// <summary>
        /// 基础词条（词条、级别、分类、备注）。仅含非违规内容的安全词条。
        /// </summary>
        private static readonly (string Word, SensitiveWordLevel Level, string Category, string Remark)[] SensitiveWordDefaults =
        [
            // 广告引流（中危：转待审）
            ("加微信", SensitiveWordLevel.Medium, "引流", "站外导流"),
            ("加我微信", SensitiveWordLevel.Medium, "引流", "站外导流"),
            ("私聊", SensitiveWordLevel.Medium, "引流", "站外导流"),
            ("加qq", SensitiveWordLevel.Medium, "引流", "站外导流"),
            ("扫二维码", SensitiveWordLevel.Medium, "引流", "站外导流"),
            ("点击链接", SensitiveWordLevel.Medium, "引流", "站外导流"),
            ("关注公众号", SensitiveWordLevel.Medium, "引流", "站外导流"),
            ("低价出售", SensitiveWordLevel.Medium, "广告", "站外交易"),
            ("厂家直销", SensitiveWordLevel.Medium, "广告", "广告话术"),
            ("招代理", SensitiveWordLevel.Medium, "广告", "广告话术"),
            ("代开发票", SensitiveWordLevel.Medium, "广告", "违法广告"),

            // 辱骂（中危：转待审）
            ("骗子", SensitiveWordLevel.Medium, "辱骂", "人身攻击"),
            ("垃圾商家", SensitiveWordLevel.Medium, "辱骂", "人身攻击"),
            ("黑心商家", SensitiveWordLevel.Medium, "辱骂", "人身攻击"),
            ("坑人", SensitiveWordLevel.Medium, "辱骂", "人身攻击"),
            ("无良", SensitiveWordLevel.Medium, "辱骂", "人身攻击"),

            // 异常内容（低危：转待审，避免刷屏与符号堆叠）
            ("。。。。。", SensitiveWordLevel.Low, "异常", "重复标点"),
            ("!!!!!", SensitiveWordLevel.Low, "异常", "重复标点")
        ];

        /// <summary>
        /// 幂等补全基础词条：只补缺失词，不覆盖运营改动过的级别与启停状态。
        /// </summary>
        private static async Task EnsureSensitiveWordsAsync(ApplicationDbContext context, ILogger logger)
        {
            var existing = await context.SensitiveWords
                .Select(w => w.Word)
                .ToListAsync();
            var existingSet = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);

            var added = 0;
            foreach (var (word, level, category, remark) in SensitiveWordDefaults)
            {
                if (existingSet.Contains(word)) continue;
                context.SensitiveWords.Add(new SensitiveWord(word, level, category, remark));
                added++;
            }

            if (added > 0)
            {
                await context.SaveChangesAsync();
                logger.LogInformation("敏感词基础词条已补全：{Count} 条", added);
            }
        }
    }
}