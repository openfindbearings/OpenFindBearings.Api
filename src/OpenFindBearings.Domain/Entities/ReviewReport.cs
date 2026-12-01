using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 评价举报（v1.0.0 评价系统）：登录用户对已发布评价的举报记录。
    /// 同一用户对同一条评价只能举报一次（唯一索引保证）。
    /// </summary>
    public class ReviewReport : BaseEntity
    {
        /// <summary>被举报的评价</summary>
        public Guid ReviewId { get; private set; }

        /// <summary>举报人</summary>
        public Guid ReporterUserId { get; private set; }

        /// <summary>举报类型</summary>
        public ReviewReportReasonType ReasonType { get; private set; }

        /// <summary>补充说明（可空，≤200 字）</summary>
        public string? Reason { get; private set; }

        /// <summary>处理状态</summary>
        public ReviewReportStatus Status { get; private set; } = ReviewReportStatus.Pending;

        /// <summary>处理人（管理员）</summary>
        public Guid? HandledBy { get; private set; }

        /// <summary>处理时间</summary>
        public DateTime? HandledAt { get; private set; }

        /// <summary>供 EF Core 使用的无参构造</summary>
        private ReviewReport() { }

        /// <summary>创建举报</summary>
        public ReviewReport(Guid reviewId, Guid reporterUserId, ReviewReportReasonType reasonType, string? reason)
        {
            ReviewId = reviewId;
            ReporterUserId = reporterUserId;
            ReasonType = reasonType;
            Reason = reason;
        }

        /// <summary>处理举报：成立或驳回，记录处理人与时间</summary>
        public void Handle(bool upheld, Guid handledBy)
        {
            Status = upheld ? ReviewReportStatus.Upheld : ReviewReportStatus.Dismissed;
            HandledBy = handledBy;
            HandledAt = DateTime.UtcNow;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}