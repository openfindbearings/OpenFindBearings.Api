using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Infrastructure.Persistence.Configurations
{
    public class CorrectionRequestConfiguration : IEntityTypeConfiguration<CorrectionRequest>
    {
        public void Configure(EntityTypeBuilder<CorrectionRequest> builder)
        {
            builder.ToTable("CorrectionRequests");

            builder.HasKey(c => c.Id);

            // 目标类型和目标ID
            builder.Property(c => c.TargetType)
                .IsRequired()
                .HasMaxLength(20);

            builder.Property(c => c.TargetId)
                .IsRequired();

            builder.Property(c => c.FieldName)
                .IsRequired()
                .HasMaxLength(100);

            builder.Property(c => c.SuggestedValue)
                .IsRequired()
                .HasMaxLength(500);

            builder.Property(c => c.OriginalValue)
                .HasMaxLength(500);

            builder.Property(c => c.Reason)
                .HasMaxLength(1000);

            builder.Property(c => c.ReviewComment)
                .HasMaxLength(500);

            // 将枚举存为字符串
            builder.Property(c => c.Status)
                .HasConversion<string>()
                .HasMaxLength(20);

            // 索引
            builder.HasIndex(c => c.Status);
            builder.HasIndex(c => c.TargetType);
            builder.HasIndex(c => c.TargetId);
            builder.HasIndex(c => c.SubmittedBy);
            builder.HasIndex(c => new { c.TargetType, c.TargetId });

            // 关系配置说明（纠错插入失败修复）：TargetType + TargetId 是运行时多态目标，不能建外键。
            // 原实现在同一 TargetId 上同时挂 Bearings 与 Merchants 两个 Restrict 外键，导致任何纠错
            // 都至少违反其中一个约束（轴承纠错违反 Merchants 外键、商家纠错违反 Bearings 外键），
            // 插入 100% 失败。目标显示名改由查询处理器按 TargetType 批量回查补齐，此处只保留索引。

            builder.HasOne(c => c.Submitter)
                .WithMany(u => u.SubmittedCorrections)
                .HasForeignKey(c => c.SubmittedBy)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(c => c.Reviewer)
                .WithMany()
                .HasForeignKey(c => c.ReviewedBy)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
