using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Infrastructure.Persistence.Configurations
{
    /// <summary>
    /// 商品域配置：服务权益目录、权益兑换订单、权益持有、货架投影。
    /// </summary>
    public class ProductConfiguration :
        IEntityTypeConfiguration<Product>,
        IEntityTypeConfiguration<ProductOrder>,
        IEntityTypeConfiguration<UserBenefit>,
        IEntityTypeConfiguration<Offer>
    {
        /// <summary>服务权益目录：Key 唯一索引，上架态与排序读取索引。</summary>
        public void Configure(EntityTypeBuilder<Product> builder)
        {
            builder.ToTable("Products");
            builder.HasKey(p => p.Id);

            builder.HasIndex(p => p.Key)
                .IsUnique()
                .HasDatabaseName("UX_Products_Key");

            builder.Property(p => p.Key).IsRequired().HasMaxLength(64);
            builder.Property(p => p.Name).IsRequired().HasMaxLength(64);
            builder.Property(p => p.Description).IsRequired().HasMaxLength(512);
            builder.Property(p => p.Icon).IsRequired().HasMaxLength(256);

            // 货架/目录读取：按上架态过滤后排序
            builder.HasIndex(p => new { p.Enabled, p.SortOrder })
                .HasDatabaseName("IX_Products_Enabled_Sort");
        }

        /// <summary>权益兑换订单：我的订单分页索引、按商品查询索引。</summary>
        public void Configure(EntityTypeBuilder<ProductOrder> builder)
        {
            builder.ToTable("Orders");
            builder.HasKey(o => o.Id);

            // 订单号唯一（卡片展示与客服定位用）
            builder.HasIndex(o => o.OrderNo).IsUnique().HasDatabaseName("UX_Orders_OrderNo");

            builder.HasIndex(o => new { o.UserId, o.CreatedAt })
                .HasDatabaseName("IX_ProductOrders_User_Created");

            builder.HasIndex(o => o.ProductId)
                .HasDatabaseName("IX_ProductOrders_Product");

            builder.Property(o => o.ProductKey).IsRequired().HasMaxLength(64);
            builder.Property(o => o.OrderNo).IsRequired().HasMaxLength(32);
            builder.Property(o => o.ProductName).IsRequired().HasMaxLength(64);
            builder.Property(o => o.Remark).HasMaxLength(256);
            builder.Property(o => o.Status).IsRequired();
        }

        /// <summary>权益持有：按用户 + 类型查询有效记录，按结束时间清理。</summary>
        public void Configure(EntityTypeBuilder<UserBenefit> builder)
        {
            builder.ToTable("UserBenefits");
            builder.HasKey(b => b.Id);

            builder.HasIndex(b => new { b.UserId, b.BenefitType })
                .HasDatabaseName("IX_UserBenefits_User_Type");

            builder.HasIndex(b => b.EndAt)
                .HasDatabaseName("IX_UserBenefits_EndAt");

            builder.Property(b => b.BenefitType).IsRequired().HasMaxLength(64);
            builder.Property(b => b.Status).IsRequired();
        }

        /// <summary>货架投影：来源唯一索引（同步 upsert 依据），可售 + 品类 + 权重 的列表索引。</summary>
        public void Configure(EntityTypeBuilder<Offer> builder)
        {
            builder.ToTable("Offers");
            builder.HasKey(o => o.Id);

            builder.HasIndex(o => new { o.SourceType, o.SourceId })
                .IsUnique()
                .HasDatabaseName("UX_Offers_Source");

            builder.HasIndex(o => new { o.Sellable, o.Kind, o.SortWeight })
                .HasDatabaseName("IX_Offers_Sellable_Kind_Sort");

            builder.Property(o => o.Title).IsRequired().HasMaxLength(128);
            builder.Property(o => o.CoverImage).HasMaxLength(512);
            builder.Property(o => o.CashPrice).HasPrecision(18, 2);
            builder.Property(o => o.SourceType).IsRequired();
            builder.Property(o => o.SellerType).IsRequired();
            builder.Property(o => o.Kind).IsRequired();
        }
    }
}