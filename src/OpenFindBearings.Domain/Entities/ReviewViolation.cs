using OpenFindBearings.Domain.Abstractions;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 评价违规命中记录（v1.0.0 评价系统）：只记录 L1 高危词命中，作为"累计违规暂停评价能力"的事实源。
    /// 高危词在提交阶段即被拒绝、不产生 TradeReview 行，因此违规次数必须单独留痕。
    /// </summary>
    public class ReviewViolation : BaseEntity
    {
        /// <summary>命中违规词的用户</summary>
        public Guid UserId { get; private set; }

        /// <summary>命中的词条或规则标识（便于复盘）</summary>
        public string? Rule { get; private set; }

        /// <summary>供 EF Core 使用的无参构造</summary>
        private ReviewViolation() { }

        /// <summary>记录一次高危词命中</summary>
        public ReviewViolation(Guid userId, string? rule)
        {
            UserId = userId;
            Rule = string.IsNullOrWhiteSpace(rule) ? null : rule.Trim();
        }
    }
}