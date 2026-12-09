using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 交易评价（v1.0.0 评价系统）：绑定一次成交（寻货单 + 方向），
    /// 一单一评由唯一索引 (DemandId, Direction) 硬保证。
    /// 评价内容经过内容安全状态机后才可公开展示，评分聚合只统计 Published。
    /// 与寻货一致采用零内联依赖：只存 DemandId/MerchantId/ReviewerUserId，不建导航属性。
    /// </summary>
    public class TradeReview : BaseEntity
    {
        /// <summary>锚定的寻货单</summary>
        public Guid DemandId { get; private set; }

        /// <summary>评价方向（本期只写 BuyerToMerchant）</summary>
        public ReviewDirection Direction { get; private set; }

        /// <summary>被评商家</summary>
        public Guid MerchantId { get; private set; }

        /// <summary>评价人（买家本人）</summary>
        public Guid ReviewerUserId { get; private set; }

        /// <summary>评分 1~5</summary>
        public int Rating { get; private set; }

        /// <summary>固定标签（来自 ReviewTags.All，最多 5 个）</summary>
        public List<string> Tags { get; private set; } = new();

        /// <summary>正文（可空，已脱敏后入库）</summary>
        public string? Content { get; private set; }

        /// <summary>当前状态（内容安全状态机）</summary>
        public ReviewStatus Status { get; private set; } = ReviewStatus.Pending;

        /// <summary>本次判定使用的模式（auto/manual），便于复盘</summary>
        public string? ModerationMode { get; private set; }

        /// <summary>命中的词条或规则标识（便于复盘词库）</summary>
        public string? ModerationRule { get; private set; }

        /// <summary>驳回原因（仅驳回态）</summary>
        public string? RejectReason { get; private set; }

        /// <summary>被脱敏的字段类型（如 phone/wechat/url），便于运营统计</summary>
        public List<string> MaskedFields { get; private set; } = new();

        /// <summary>是否匿名（默认匿名，减少报复性评价动机）</summary>
        public bool IsAnonymous { get; private set; } = true;

        /// <summary>首次发布时间（UTC）</summary>
        public DateTime? PublishedAt { get; private set; }

        /// <summary>商家回复正文（公开显示，可修改覆盖，最长 200 字）</summary>
        public string? MerchantReply { get; private set; }

        /// <summary>商家回复时间（UTC）</summary>
        public DateTime? MerchantRepliedAt { get; private set; }

        /// <summary>供 EF Core 使用的无参构造</summary>
        private TradeReview() { }

        /// <summary>
        /// 商家回复评价（v1.0.0 评价回复）：仅已发布评价可回复；写入正文与 UTC 时间，重复调用按最新覆盖。
        /// </summary>
        /// <param name="content">回复正文（1~200 字，首尾空白裁剪）</param>
        public void ReplyByMerchant(string content)
        {
            if (Status != ReviewStatus.Published)
                throw new InvalidOperationException("仅已发布的评价可回复");

            var text = (content ?? string.Empty).Trim();
            if (text.Length == 0)
                throw new InvalidOperationException("回复内容不能为空");
            if (text.Length > 200)
                throw new InvalidOperationException("回复内容最多 200 字");

            MerchantReply = text;
            MerchantRepliedAt = DateTime.UtcNow;
            UpdateTimestamp();
        }

        /// <summary>
        /// 创建评价（同时按判定结果落状态）：
        /// 高危词命中在应用层直接拒绝，不进入本构造函数。
        /// </summary>
        public TradeReview(
            Guid demandId,
            ReviewDirection direction,
            Guid merchantId,
            Guid reviewerUserId,
            int rating,
            IEnumerable<string> tags,
            string? content,
            bool isAnonymous,
            ReviewStatus status,
            string moderationMode,
            string? moderationRule,
            IEnumerable<string> maskedFields)
        {
            DemandId = demandId;
            Direction = direction;
            MerchantId = merchantId;
            ReviewerUserId = reviewerUserId;
            Rating = rating;
            Tags = tags.Distinct().ToList();
            Content = content;
            IsAnonymous = isAnonymous;
            Status = status;
            ModerationMode = moderationMode;
            ModerationRule = moderationRule;
            MaskedFields = maskedFields.Distinct().ToList();
            PublishedAt = status == ReviewStatus.Published ? DateTime.UtcNow : null;
        }

        /// <summary>管理员审核通过：待审或隐藏转为已发布</summary>
        public void Approve()
        {
            SetStatus(ReviewStatus.Published);
            RejectReason = null;
            PublishedAt ??= DateTime.UtcNow;
        }

        /// <summary>管理员驳回：记录原因，仅提交者可见</summary>
        public void Reject(string reason)
        {
            SetStatus(ReviewStatus.Rejected);
            RejectReason = reason;
        }

        /// <summary>从公开展示隐藏（不删除）</summary>
        public void Hide(string reason)
        {
            // 改动说明（2026-12-09 全量测试 G7）：管理员在后台填写的隐藏原因此前无接收方、填完即丢，
            //   现复用 RejectReason 列（语义即处置原因）落库，历史数据无需迁移
            SetStatus(ReviewStatus.Hidden);
            RejectReason = reason;
        }

        /// <summary>软删除（保留审计）</summary>
        public void Remove(string reason)
        {
            // 改动说明（2026-12-09 全量测试 G7）：同 Hide，处置原因落 RejectReason
            SetStatus(ReviewStatus.Removed);
            RejectReason = reason;
            Deactivate();
        }

        /// <summary>举报达阈值时自动转待审，等待人工复核</summary>
        public void SendToPending(string rule)
        {
            SetStatus(ReviewStatus.Pending);
            ModerationRule = rule;
        }

        /// <summary>统一更新状态并刷新时间戳</summary>
        private void SetStatus(ReviewStatus status)
        {
            Status = status;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}