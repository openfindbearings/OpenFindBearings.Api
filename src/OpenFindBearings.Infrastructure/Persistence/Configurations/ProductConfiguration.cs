using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Infrastructure.Persistence.Configurations
{
    /// <summary>
    /// 商品域配置（v3.0.0）：商品目录、商品订单、权益持有、货架投影。
    /// 原 MallItems / MallOrders 的配置在批次二下线后删除。
    /// </summary>
    public class ProductConfiguration :
        IEntityTypeConfiguration<Product>,
        IEntityTypeConfiguration<ProductOrder>,
        IEntityTypeConfiguration<UserBenefit>,
        IEntityTypeConfiguration<Offer>
    {
        /// <summary>
        /// 商品目录：Key 唯一索引（履约策略与幂等前缀锚点），商家维度审核查询索引。
        /// </summary>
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
            // 商家商品 Icon 兼作图片对象存储相对路径，放宽到 256
            builder.Property(p => p.Icon).IsRequired().HasMaxLength(256);
            builder.Property(p => p.Kind).IsRequired();
            builder.Property(p => p.IssuerType).IsRequired();
            builder.Property(p => p.PriceMode).IsRequired();
            builder.Property(p => p.CashPrice).HasPrecision(18, 2);
            builder.Property(p => p.ServiceSpec).HasMaxLength(2048);
            builder.Property(p => p.AuditRemark).HasMaxLength(256);

            // 商家维度：我的商品 + 待审队列
            builder.HasIndex(p => new { p.OwnerMerchantId, p.AuditState })
                .HasDatabaseName("IX_Products_Owner_Audit");

            // 货架/目录读取：按形态与上架态过滤后排序
            builder.HasIndex(p => new { p.Kind, p.Enabled, p.SortOrder })
                .HasDatabaseName("IX_Products_Kind_Enabled_Sort");
        }

        /// <summary>
        /// 商品订单：我的订单分页索引、按商品查询索引、发货状态索引。
        /// </summary>
        public void Configure(EntityTypeBuilder<ProductOrder> builder)
        {
            // v3.2.0 表名对齐主流电商：兑换订单与未来交易订单共用 Orders
            builder.ToTable("Orders");
            builder.HasKey(o => o.Id);

            // 订单号唯一（卡片展示与客服定位用）
            builder.HasIndex(o => o.OrderNo).IsUnique().HasDatabaseName("UX_Orders_OrderNo");

            builder.HasIndex(o => new { o.UserId, o.CreatedAt })
                .HasDatabaseName("IX_ProductOrders_User_Created");

            builder.HasIndex(o => o.ProductId)
                .HasDatabaseName("IX_ProductOrders_Product");

            builder.HasIndex(o => new { o.ShipStatus, o.ShippedAt })
                .HasDatabaseName("IX_ProductOrders_Ship_Shipped");

            builder.Property(o => o.ProductKey).IsRequired().HasMaxLength(64);
            builder.Property(o => o.OrderNo).IsRequired().HasMaxLength(32);
            builder.Property(o => o.OrderType).IsRequired();
            builder.Property(o => o.ProductName).IsRequired().HasMaxLength(64);
            builder.Property(o => o.Remark).HasMaxLength(256);
            builder.Property(o => o.CashPaid).HasPrecision(18, 2);
            builder.Property(o => o.ReceiverName).HasMaxLength(32);
            builder.Property(o => o.ReceiverPhone).HasMaxLength(32);
            builder.Property(o => o.ReceiverAddress).HasMaxLength(256);
            builder.Property(o => o.ShipTracking).HasMaxLength(64);
            builder.Property(o => o.Status).IsRequired();
            builder.Property(o => o.ShipStatus).IsRequired();
        }

        /// <summary>
        /// 权益持有：按用户 + 类型查询有效记录，按结束时间清理。
        /// </summary>
        public void Configure(EntityTypeBuilder<UserBenefit> builder)
        {
            builder.ToTable("UserBenefits");
            builder.HasKey(b => b.Id);

            builder.HasIndex(b => new { b.UserId, b.BenefitType })
                .HasDatabaseName("IX_UserBenefits_User_Type");

            builder.HasIndex(b => b.EndAt)
                .HasDatabaseName("IX_UserBenefits_EndAt");

            builder.Property(b => b.BenefitType).IsRequired().HasMaxLength(64);
            // v3.1.0 持有状态：开源恒为 Active，闭源囤积模式复用同列
            builder.Property(b => b.Status).IsRequired();
        }

        /// <summary>
        /// 货架投影：来源唯一索引（同步 upsert 依据），可售 + 品类 + 权重 的列表索引。
        /// </summary>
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
            builder.Property(o => o.PriceMode).IsRequired();
        }
    }
}