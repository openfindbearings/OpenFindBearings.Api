using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 敏感词词条（v1.0.0 评价系统）：内容安全的可运营载体。
    /// 落库而非写死代码：词条会持续增删，且需要启停、分类、备注等运营属性。
    /// 匹配侧在启动时全量加载并按级别合并成正则，运行期单次扫描。
    /// </summary>
    public class SensitiveWord : BaseEntity
    {
        /// <summary>词条本体（唯一，大小写不敏感匹配）</summary>
        public string Word { get; private set; } = string.Empty;

        /// <summary>级别：高危拒绝 / 中危转待审 / 低危清洗</summary>
        public SensitiveWordLevel Level { get; private set; }

        /// <summary>分类：政治/色情/暴恐/违禁/赌博诈骗/辱骂/广告/引流</summary>
        public string Category { get; private set; } = string.Empty;

        /// <summary>是否启用（停用后不参与匹配，不删除）</summary>
        public bool IsEnabled { get; private set; } = true;

        /// <summary>备注（来源、添加原因）</summary>
        public string? Remark { get; private set; }

        /// <summary>供 EF Core 使用的无参构造</summary>
        private SensitiveWord() { }

        /// <summary>创建词条</summary>
        public SensitiveWord(string word, SensitiveWordLevel level, string category, string? remark)
        {
            Word = word;
            Level = level;
            Category = category;
            Remark = remark;
        }

        /// <summary>编辑词条内容与分级</summary>
        public void Update(string word, SensitiveWordLevel level, string category, string? remark)
        {
            Word = word;
            Level = level;
            Category = category;
            Remark = remark;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>启停词条</summary>
        public void SetEnabled(bool enabled)
        {
            IsEnabled = enabled;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}