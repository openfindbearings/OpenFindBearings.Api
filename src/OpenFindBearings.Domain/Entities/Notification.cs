using OpenFindBearings.Domain.Abstractions;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 站内信通知实体：定向 1 对 1 写扩散（每个收件人一行），
    /// 由领域事件订阅者在命令事务提交后写入，供 Taro 消息中心与未读角标消费
    /// </summary>
    public class Notification : BaseEntity
    {
        /// <summary>通知类型：商户入驻审核通过</summary>
        public const string TypeMerchantApproved = "merchant_approved";
        /// <summary>通知类型：商户入驻审核拒绝</summary>
        public const string TypeMerchantRejected = "merchant_rejected";
        /// <summary>通知类型：收到管理员提名邀请</summary>
        public const string TypeNominationReceived = "nomination_received";
        /// <summary>通知类型：自己发出的提名已被接受</summary>
        public const string TypeNominationAccepted = "nomination_accepted";
        // 改动说明（v2.9.0 邀请确认制）：员工邀请两类站内信——发给被邀人（待确认）与发给发起人（已同意）
        public const string TypeStaffJoinInvited = "staff_join_invited";
        public const string TypeStaffJoinAccepted = "staff_join_accepted";
        /// <summary>通知类型：系统通用</summary>
        public const string TypeSystem = "system";
        /// <summary>纠错审核结果通知类型（v2.14.0）</summary>
        public const string TypeCorrectionProcessed = "correction_processed";

        /// <summary>意见反馈回复通知类型（v2.22.1）：管理员回复后发给提交人</summary>
        public const string TypeFeedbackReplied = "feedback_replied";

        /// <summary>
        /// 关店/解除归属通知（v2.17.0）：商户离场时发给全部在职成员
        /// </summary>
        public const string TypeMerchantClosed = "merchant_closed";
        /// <summary>牌级到期提醒（v2.19.0）：一期结束前 7 天发给全部在职成员，避免静默掉档</summary>
        public const string TypeMerchantGrade = "merchant_grade";
        /// <summary>寻货通知类型（v1.35.0）：收到新应答/被选定/需求关闭/已下架，前端图标映射同口径</summary>
        public const string TypeSourcing = "sourcing";
        // 改动说明（v2.13.2 常量收敛）：礼品订单四类通知原以裸字符串写在 MallService/MallAutoConfirmJob
        /// <summary>礼品已发货通知（发给买家）</summary>
        public const string TypeGiftShipped = "gift_shipped";
        /// <summary>礼品订单退款通知（发给买家）</summary>
        public const string TypeGiftRefunded = "gift_refunded";
        /// <summary>新礼品订单通知（发给商家管理员）</summary>
        public const string TypeGiftOrder = "gift_order";
        /// <summary>礼品订单自动确认结算通知（发给商家管理员）</summary>
        public const string TypeGiftSettlement = "gift_settlement";
        // 改动说明（v1.0.1 评价系统）：举报处理结果通知举报人
        public const string TypeReviewReportHandled = "review_report_handled";
        /// <summary>纠错业务对象类型（bizType，跳转定位纠错详情）</summary>
        public const string BizCorrection = "correction";
        /// <summary>意见反馈业务对象类型（bizType，跳转定位反馈详情）</summary>
        public const string BizFeedback = "feedback";
        /// <summary>商城订单业务对象类型（bizType，跳转定位订单）</summary>
        public const string BizMallOrder = "mall_order";

        /// <summary>
        /// 寻货需求业务对象类型（bizType，跳转定位寻货详情）。
        /// 改动说明（v1.6.0 深链修复）：原寻货通知以字面量 "SourcingDemand" 传 bizType，
        ///   前端未登记该值导致"点去处理无跳转"；收敛为正式常量，前端据此路由寻货详情
        /// </summary>
        public const string BizSourcingDemand = "sourcing_demand";

        /// <summary>业务类型：商户（前端据此跳转商户页）</summary>
        public const string BizMerchant = "merchant";
        /// <summary>业务类型：提名邀请（前端据此跳转入驻向导邀请相位）</summary>
        public const string BizNomination = "nomination";
        // 改动说明（v1.0.1 评价系统）：举报结果通知的业务关联类型
        public const string BizReview = "review";

        /// <summary>收件人用户 ID</summary>
        public Guid UserId { get; private set; }

        /// <summary>通知类型（Type* 常量）</summary>
        public string Type { get; private set; } = TypeSystem;

        /// <summary>标题</summary>
        public string Title { get; private set; } = string.Empty;

        /// <summary>正文</summary>
        public string Body { get; private set; } = string.Empty;

        /// <summary>业务类型（Biz* 常量，可空=无跳转）</summary>
        public string? BizType { get; private set; }

        /// <summary>业务对象 ID（跳转定位用）</summary>
        public Guid? BizId { get; private set; }

        /// <summary>是否已读</summary>
        public bool IsRead { get; private set; }

        /// <summary>已读时间（UTC）</summary>
        public DateTime? ReadAt { get; private set; }

        /// <summary>EF 构造函数</summary>
        protected Notification() { }

        /// <summary>
        /// 新建站内信：创建即未读，时间戳由基类置 UTC
        /// </summary>
        /// <param name="userId">收件人用户 ID</param>
        /// <param name="type">通知类型常量</param>
        /// <param name="title">标题</param>
        /// <param name="body">正文</param>
        /// <param name="bizType">业务类型（可空）</param>
        /// <param name="bizId">业务对象 ID（可空）</param>
        public Notification(Guid userId, string type, string title, string body,
            string? bizType = null, Guid? bizId = null)
        {
            UserId = userId;
            Type = type;
            Title = title;
            Body = body;
            BizType = bizType;
            BizId = bizId;
            IsRead = false;
        }

        /// <summary>
        /// 标记已读（幂等：已读则跳过）
        /// </summary>
        public void MarkRead()
        {
            if (IsRead) return;
            IsRead = true;
            ReadAt = DateTime.UtcNow;
            UpdateTimestamp();
        }
    }
}
