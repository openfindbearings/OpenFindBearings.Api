using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Aggregates;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Infrastructure.Persistence.Data
{
    public class ApplicationDbContext : DbContext
    {
        // ============ 核心业务 ============
        public DbSet<Bearing> Bearings { get; set; }
        public DbSet<BearingType> BearingTypes { get; set; }
        public DbSet<Brand> Brands { get; set; }
        public DbSet<Merchant> Merchants { get; set; }
        public DbSet<MerchantBearing> MerchantBearings { get; set; }
        public DbSet<BearingInterchange> BearingInterchanges { get; set; }
        public DbSet<CorrectionRequest> CorrectionRequests { get; set; }
        public DbSet<MerchantDocument> MerchantDocuments { get; set; }

        // ============ 用户与权限 ============
        public DbSet<User> Users { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<Permission> Permissions { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }

        // ============ 用户收藏与历史 ============
        public DbSet<UserBearingFavorite> UserFavorites { get; set; }
        public DbSet<UserMerchantFollow> UserFollows { get; set; }
        public DbSet<UserBearingHistory> UserBearingHistories { get; set; }
        public DbSet<UserMerchantHistory> UserMerchantHistories { get; set; }

        // ============ 行为日志与API调用 ============
        public DbSet<UserBehaviorLog> UserBehaviorLogs { get; set; }
        public DbSet<ApiCallLog> ApiCallLogs { get; set; }

        // ============ 审计与配置 ============
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<SystemConfig> SystemConfigs { get; set; }

        // ============ 邀请管理 ============
        public DbSet<StaffInvitation> StaffInvitations { get; set; }

        // ============ 付费记录 ============
        public DbSet<PaymentRecord> PaymentRecords { get; set; }

        // ============ 用户偏好 ============
        public DbSet<UserPreference> UserPreferences { get; set; }

    // 改动说明：站内信通知表（审核结果/提名邀请等事件订阅落库）
        public DbSet<Notification> Notifications { get; set; }

        // v1.32.0 积分底座：账户/流水/规则三表
        public DbSet<PointAccount> PointAccounts { get; set; }
        public DbSet<PointTransaction> PointTransactions { get; set; }
        public DbSet<PointGrantRule> PointGrantRules { get; set; }
        public DbSet<PointRewardClaim> PointRewardClaims { get; set; }
        // v2.7.0 G7：用户积分等级阈值表（按累计获得积分落档，纯展示）
        public DbSet<PointLevel> PointLevels { get; set; }
        // v1.35.0 寻货：需求与应答（零内联依赖聚合，只存外部 Id）
        public DbSet<SourcingDemand> SourcingDemands { get; set; }
        public DbSet<SourcingResponse> SourcingResponses { get; set; }
        // v1.5.0 寻货多行标书：应答型号行（报价/库存/交期按行携带）
        public DbSet<SourcingResponseItem> SourcingResponseItems { get; set; }
        // v2.18.0 T1 撮合会话：绑定"寻货单 × 商户"的私域对话（会话容器 + 文本消息）
        public DbSet<SourcingConversation> SourcingConversations { get; set; }
        public DbSet<SourcingMessage> SourcingMessages { get; set; }

        // v2.21.0 型号线索：记录型号库未收录型号的出现次数，供管理员判断是否建档
        public DbSet<BearingLead> BearingLeads { get; set; }

        // v2.22.1 意见反馈：用户提交的建议/问题/举报 + 管理员一次性回复
        public DbSet<UserFeedback> UserFeedbacks { get; set; }

        // v2.1.0 成就子系统：成就定义目录 + 一表双轨解锁进度（个人/商户）
        public DbSet<AchievementDefinition> AchievementDefinitions { get; set; }
        public DbSet<AchievementUnlock> AchievementUnlocks { get; set; }

        // v2.3.0 商城虚拟权益：商品目录 + 兑换订单
        public DbSet<MallItem> MallItems { get; set; }
        public DbSet<MallOrder> MallOrders { get; set; }

        // v3.0.0 商品域：商品目录、商品订单、权益持有、货架投影（替代 MallItems/MallOrders，批次二下线旧表）
        public DbSet<Product> Products { get; set; }
        public DbSet<ProductOrder> ProductOrders { get; set; }
        public DbSet<UserBenefit> UserBenefits { get; set; }
        public DbSet<Offer> Offers { get; set; }

        // v2.4.0 商家经济：商家金库账户与流水
        public DbSet<MerchantPointAccount> MerchantPointAccounts { get; set; }
        public DbSet<MerchantPointTransaction> MerchantPointTransactions { get; set; }

        // v2.6.0 集体任务与排行：任务定义 + 完成台账
        public DbSet<MerchantTaskDefinition> MerchantTaskDefinitions { get; set; }
        public DbSet<MerchantTaskCompletion> MerchantTaskCompletions { get; set; }
        // v1.0.0 评价系统：评价主表、举报表、敏感词词库
        public DbSet<OpenFindBearings.Domain.Entities.TradeReview> TradeReviews { get; set; }
        public DbSet<OpenFindBearings.Domain.Entities.ReviewReport> ReviewReports { get; set; }
        public DbSet<OpenFindBearings.Domain.Entities.SensitiveWord> SensitiveWords { get; set; }

        /// <summary>评价违规命中记录（v1.0.1，L1 高危词累计）</summary>
        public DbSet<OpenFindBearings.Domain.Entities.ReviewViolation> ReviewViolations { get; set; }

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // 应用所有配置
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            // 自动更新审计字段
            foreach (var entry in ChangeTracker.Entries<BaseEntity>())
            {
                if (entry.State == EntityState.Modified)
                {
                    entry.Entity.UpdateTimestamp();
                }
            }

            return await base.SaveChangesAsync(cancellationToken);
        }
    }
}
