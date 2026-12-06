using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Infrastructure.Persistence.Configurations
{
    /// <summary>
    /// 买家收货地址配置（v3.3.0）：按用户查询与默认地址唯一性。
    /// </summary>
    public class UserAddressConfiguration : IEntityTypeConfiguration<UserAddress>
    {
        /// <summary>表名、索引与字段长度</summary>
        public void Configure(EntityTypeBuilder<UserAddress> builder)
        {
            builder.ToTable("UserAddresses");
            builder.HasKey(a => a.Id);

            // 我的地址列表与默认地址查询走该索引
            builder.HasIndex(a => new { a.UserId, a.IsDefault })
                .HasDatabaseName("IX_UserAddresses_UserId_IsDefault");

            builder.Property(a => a.ReceiverName).IsRequired().HasMaxLength(50);
            builder.Property(a => a.Phone).IsRequired().HasMaxLength(20);
            builder.Property(a => a.Province).HasMaxLength(50);
            builder.Property(a => a.City).HasMaxLength(50);
            builder.Property(a => a.District).HasMaxLength(50);
            builder.Property(a => a.Detail).IsRequired().HasMaxLength(200);
            builder.Property(a => a.IsDefault).IsRequired();
        }
    }
}