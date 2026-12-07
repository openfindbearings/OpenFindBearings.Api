namespace OpenFindBearings.Application.DTOs
{
    /// <summary>
    /// 评价展示 DTO（v1.0.0 评价系统）：匿名评价不暴露评价人身份。
    /// </summary>
    public class TradeReviewDto
    {
        /// <summary>评价标识</summary>
        public Guid Id { get; set; }

        /// <summary>商家标识</summary>
        public Guid MerchantId { get; set; }

        /// <summary>商家名称（列表展示）</summary>
        public string? MerchantName { get; set; }

        /// <summary>评价人标识（公开列表匿名评价为空；管理端与本人视图始终下发）</summary>
        public Guid? ReviewerUserId { get; set; }

        /// <summary>评分 1~5</summary>
        public int Rating { get; set; }

        /// <summary>标签</summary>
        public List<string> Tags { get; set; } = new();

        /// <summary>正文（已脱敏）</summary>
        public string? Content { get; set; }

        /// <summary>评价人展示名（匿名时为"匿名用户"）</summary>
        public string ReviewerDisplayName { get; set; } = "匿名用户";

        /// <summary>状态（管理端与"我提交的"可见，公开列表恒为已发布）</summary>
        public int Status { get; set; }

        /// <summary>驳回原因（仅本人与管理端可见）</summary>
        public string? RejectReason { get; set; }

        /// <summary>发布时间</summary>
        public DateTime? PublishedAt { get; set; }

        /// <summary>创建时间</summary>
        public DateTime CreatedAt { get; set; }

        /// <summary>商家回复正文（无回复为 null，公开显示）</summary>
        public string? MerchantReply { get; set; }

        /// <summary>商家回复时间（UTC）</summary>
        public DateTime? MerchantRepliedAt { get; set; }
    }

    /// <summary>
    /// 待评价项（v1.0.0）：已成交但尚未评价的寻货单。
    /// </summary>
    public class PendingReviewDto
    {
        /// <summary>寻货单标识</summary>
        public Guid DemandId { get; set; }

        /// <summary>型号</summary>
        public string PartNumber { get; set; } = string.Empty;

        /// <summary>品牌</summary>
        public string? Brand { get; set; }

        /// <summary>成交商家</summary>
        public Guid MerchantId { get; set; }

        /// <summary>商家名称</summary>
        public string? MerchantName { get; set; }

        /// <summary>成交时间</summary>
        public DateTime? FeedbackAt { get; set; }

        /// <summary>剩余可评价天数（0 表示即将到期）</summary>
        public int DaysLeft { get; set; }
    }

    /// <summary>
    /// 举报项（v1.0.0 评价系统，管理端）
    /// </summary>
    public class ReviewReportDto
    {
        /// <summary>举报标识</summary>
        public Guid Id { get; set; }

        /// <summary>被举报评价</summary>
        public Guid ReviewId { get; set; }

        /// <summary>被举报评价正文摘要</summary>
        public string? ReviewContent { get; set; }

        /// <summary>被举报评价当前状态</summary>
        public int ReviewStatus { get; set; }

        /// <summary>举报人</summary>
        public Guid ReporterUserId { get; set; }

        /// <summary>举报类型</summary>
        public int ReasonType { get; set; }

        /// <summary>补充说明</summary>
        public string? Reason { get; set; }

        /// <summary>处理状态</summary>
        public int Status { get; set; }

        /// <summary>处理时间</summary>
        public DateTime? HandledAt { get; set; }

        /// <summary>创建时间</summary>
        public DateTime CreatedAt { get; set; }
    }
}