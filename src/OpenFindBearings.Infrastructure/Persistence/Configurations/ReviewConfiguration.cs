using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Infrastructure.Persistence.Configurations
{
    /// <summary>
    /// 评价系统三表配置（v1.0.0）：评价主表、举报表、敏感词词库表。
    /// 零内联依赖：只存 DemandId/MerchantId/ReviewerUserId，不建导航属性，保持可整体拆出的边界。
    /// </summary>
    public class TradeReviewConfiguration : IEntityTypeConfiguration<TradeReview>
    {
        /// <summary>评价主表：一单一评唯一索引、商家评分聚合索引、审核队列索引</summary>
        public void Configure(EntityTypeBuilder<TradeReview> builder)
        {
            builder.ToTable("TradeReviews");
            builder.HasKey(r => r.Id);

            builder.Property(r => r.DemandId).IsRequired();
            builder.Property(r => r.Direction).IsRequired();
            builder.Property(r => r.MerchantId).IsRequired();
            builder.Property(r => r.ReviewerUserId).IsRequired();
            builder.Property(r => r.Rating).IsRequired();
            // 改动说明（v1.0.1）：列长放宽到 2000，允许运营把 Review.MaxContentLength 调大；
            // 提交侧仍按配置值（默认 500）校验，列长只是兜底上限
            builder.Property(r => r.Content).HasMaxLength(2000);
            builder.Property(r => r.Status).IsRequired();
            builder.Property(r => r.ModerationMode).HasMaxLength(20);
            builder.Property(r => r.ModerationRule).HasMaxLength(200);
            builder.Property(r => r.RejectReason).HasMaxLength(200);
            builder.Property(r => r.IsAnonymous).IsRequired().HasDefaultValue(true);
            // 商家回复（v1.0.0 评价回复）：公开显示，可覆盖修改，最长 200 字
            builder.Property(r => r.MerchantReply).HasMaxLength(200);

            // 一单一评：同一寻货单同一方向只能有一条评价
            builder.HasIndex(r => new { r.DemandId, r.Direction }).IsUnique();
            // 商家评分聚合与评价列表
            builder.HasIndex(r => new { r.MerchantId, r.Status, r.PublishedAt });
            // 管理端审核队列（按状态 + 创建时间）
            builder.HasIndex(r => new { r.Status, r.CreatedAt });
            // 我提交的评价
            builder.HasIndex(r => new { r.ReviewerUserId, r.CreatedAt });
        }
    }

    /// <summary>
    /// 评价举报表配置（v1.0.0）：同一用户对同一评价只能举报一次。
    /// </summary>
    public class ReviewReportConfiguration : IEntityTypeConfiguration<ReviewReport>
    {
        /// <summary>举报表：唯一举报索引与待处理队列索引</summary>
        public void Configure(EntityTypeBuilder<ReviewReport> builder)
        {
            builder.ToTable("ReviewReports");
            builder.HasKey(r => r.Id);

            builder.Property(r => r.ReviewId).IsRequired();
            builder.Property(r => r.ReporterUserId).IsRequired();
            builder.Property(r => r.ReasonType).IsRequired();
            builder.Property(r => r.Reason).HasMaxLength(200);
            builder.Property(r => r.Status).IsRequired();

            // 同一用户对同一评价只能举报一次
            builder.HasIndex(r => new { r.ReviewId, r.ReporterUserId }).IsUnique();
            // 待处理举报队列
            builder.HasIndex(r => new { r.Status, r.CreatedAt });
        }
    }

    /// <summary>
    /// 敏感词词库表配置（v1.0.0）：词条唯一、按级别与启停过滤。
    /// </summary>
    public class SensitiveWordConfiguration : IEntityTypeConfiguration<SensitiveWord>
    {
        /// <summary>词库表：词条唯一索引与启用状态索引</summary>
        public void Configure(EntityTypeBuilder<SensitiveWord> builder)
        {
            builder.ToTable("SensitiveWords");
            builder.HasKey(w => w.Id);

            builder.Property(w => w.Word).IsRequired().HasMaxLength(100);
            builder.Property(w => w.Level).IsRequired();
            builder.Property(w => w.Category).IsRequired().HasMaxLength(50);
            builder.Property(w => w.IsEnabled).IsRequired().HasDefaultValue(true);
            builder.Property(w => w.Remark).HasMaxLength(200);

            builder.HasIndex(w => w.Word).IsUnique();
            builder.HasIndex(w => new { w.Level, w.IsEnabled });
        }
    }

    /// <summary>
    /// 评价违规命中表配置（v1.0.1）：按用户与时间窗计数，支撑"累计 L1 命中暂停评价能力"。
    /// </summary>
    public class ReviewViolationConfiguration : IEntityTypeConfiguration<ReviewViolation>
    {
        /// <summary>违规记录：用户 + 时间索引满足窗口计数</summary>
        public void Configure(EntityTypeBuilder<ReviewViolation> builder)
        {
            builder.ToTable("ReviewViolations");
            builder.HasKey(v => v.Id);
            builder.Property(v => v.UserId).IsRequired();
            builder.Property(v => v.Rule).HasMaxLength(200);
            builder.HasIndex(v => new { v.UserId, v.CreatedAt });
        }
    }
}