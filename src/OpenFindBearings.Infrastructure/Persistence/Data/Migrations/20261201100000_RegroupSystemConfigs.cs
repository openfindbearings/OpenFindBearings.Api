using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFindBearings.Infrastructure.Persistence.Data.Migrations
{
    /// <summary>
    /// 系统配置分组重划分（v1.59.30）：原 Business 组混装 22 项、横跨反馈/礼品/商家牌级/寻货回执/
    /// 引流分成/时区六个主题，Admin 系统配置页表现成一张过长的表。此迁移按业务域把它们拆到
    /// Sourcing(寻货)、Merchant(商家等级)、Points(积分与金库)、System(系统运行) 四个组，
    /// 每组项数落在 6~11 之间，页面按域呈现。
    /// 说明：EnsureConfigKeysAsync 只补缺失键、不覆盖存量行的 Group，故存量必须由本迁移改写。
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261201100000_RegroupSystemConfigs")]
    public partial class RegroupSystemConfigs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 寻货：寻货配额与成交回执反刷同属寻货域
            migrationBuilder.Sql("""
                UPDATE "SystemConfigs"
                SET "Group" = 'Sourcing', "UpdatedAt" = now()
                WHERE "Key" LIKE 'Business.SourcingFeedback%';
                """);

            // 商家等级：卡级门槛、升档礼、保级窗口、金牌金库门槛
            migrationBuilder.Sql("""
                UPDATE "SystemConfigs"
                SET "Group" = 'Merchant', "UpdatedAt" = now()
                WHERE "Key" LIKE 'Business.Merchant%';
                """);

            // 积分与金库：成员上供(trickle)与挂礼结算上限
            migrationBuilder.Sql("""
                UPDATE "SystemConfigs"
                SET "Group" = 'Points', "UpdatedAt" = now()
                WHERE "Key" LIKE 'Business.Trickle%'
                   OR "Key" IN ('Business.GiftSettleMonthlyCap', 'Business.GiftReceiverMonthlyLimit', 'Business.GiftPriceCeiling');
                """);

            // 系统运行：业务日界偏移与意见反馈日限，与限流/可信度阈值同属运行参数
            migrationBuilder.Sql("""
                UPDATE "SystemConfigs"
                SET "Group" = 'System', "UpdatedAt" = now()
                WHERE "Key" IN ('Business.TimeZoneOffsetHours', 'Business.FeedbackDailyLimit');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 原 Business 组的全部键都以 Business. 前缀命名，一条即可回滚到拆分前的归组
            migrationBuilder.Sql("""
                UPDATE "SystemConfigs"
                SET "Group" = 'Business', "UpdatedAt" = now()
                WHERE "Key" LIKE 'Business.%';
                """);
        }
    }
}