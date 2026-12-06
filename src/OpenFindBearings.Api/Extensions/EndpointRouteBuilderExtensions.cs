using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenFindBearings.Api.Endpoints;

namespace OpenFindBearings.Api.Extensions
{
    /// <summary>
    /// 端点映射扩展方法
    /// </summary>
    public static class EndpointRouteBuilderExtensions
    {
        public static void MapApiEndpoints(this IEndpointRouteBuilder app)
        {
            // ============ 按模块映射端点 ============

            // 公共接口（无需认证）
            app.MapPublicEndpoints();

            // 分享素材（二维码/海报，匿名；BFF 转发给移动端）
            app.MapShareEndpoints();

            // 移动端接口（部分需要认证）
            app.MapMobileEndpoints();

            // 用户接口（需登录）
            app.MapUserEndpoints();

            // 商家管理接口（需商家角色）
            app.MapMerchantEndpoints();

            // 商户入驻接口（需登录，自助申请/认领/状态查询）
            app.MapMerchantApplicationEndpoints();

            // 管理员接口（需管理员角色）
            app.MapAdminEndpoints();

            // 内部服务接口（商品库存/积分，仅校验 X-Internal-Token）
            app.MapInternalEndpoints();

        // 改动说明：站内信端点（消息中心/未读角标）
        app.MapNotificationEndpoints();

        // v1.32.0 积分底座：账户/签到/流水 + Admin 规则配置
        app.MapPointsEndpoints();
        // v1.35.0 寻货：需求发布/应答/选定 + Admin 治理
        app.MapSourcingEndpoints();
        // v1.0.0 评价系统：商家评价列表/提交/待评价/我的/举报 + Admin 审核与敏感词
        // 改动说明（2026-12-02 修复）：本文件此前漏调 MapReviewEndpoints，导致评价全部端点 404
        app.MapReviewEndpoints();
        // v2.18.0 T1 撮合会话：绑定"寻货单 × 商户"的私域对话（列表/消息/已读/未读计数）
        app.MapConversationEndpoints();
        // v2.1.0 成就子系统：个人成就墙/我的徽章排 + 商户徽章排
        app.MapAchievementEndpoints();
        // v2.3.0 商城虚拟权益：目录/兑换/我的订单 + Admin 目录管理
        app.MapMallEndpoints();
        // v2.4.0 商家经济：商家挂礼/金库/礼品订单 + 审核退款
        // v2.10.1 游戏中心：/api/games/{key}/* 插件式统一端点（IGameProvider 按 Key 路由）
        app.MapGameEndpoints();

            // 系统配置接口（内部服务拉取）

        }

        public static void MapAllMapHealthChecks(this IEndpointRouteBuilder app)
        {
            // 传统风格（友好响应）
            app.MapHealthChecks("/health", new HealthCheckOptions
            {
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "application/json";
                    var result = new
                    {
                        status = report.Status.ToString(),
                        checks = report.Entries.Select(e => new
                        {
                            name = e.Key,
                            status = e.Value.Status.ToString(),
                            description = e.Value.Description
                        }),
                        duration = report.TotalDuration
                    };
                    await context.Response.WriteAsJsonAsync(result);
                }
            }).AllowAnonymous();

            // K8s 风格（简洁响应）
            app.MapHealthChecks("/healthz", new HealthCheckOptions
            {
                Predicate = _ => true,
                ResponseWriter = async (context, report) =>
                {
                    // 修改这里：只有 Unhealthy 才返回 503，Degraded 返回 200
                    var statusCode = report.Status == HealthStatus.Unhealthy ? 503 : 200;
                    context.Response.StatusCode = statusCode;

                    await context.Response.WriteAsync(report.Status.ToString());
                }
            }).AllowAnonymous();

            // --- A. 存活探针 (/health/live) ---
            // 职责：只检查进程是否死锁。
            // 策略：不执行任何注册的检查项 (Predicate = false)。
            app.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                Predicate = _ => false
            }).AllowAnonymous();

            // --- B. 就绪探针 (/health/ready) ---
            // 职责：检查是否准备好接收流量。
            // 排除 "db" 标签的检查，避免数据库迁移期间探针失败。
            app.MapHealthChecks("/health/ready", new HealthCheckOptions
            {
                Predicate = check => !check.Tags.Contains("db")
            }).AllowAnonymous();
        }
    }
}
