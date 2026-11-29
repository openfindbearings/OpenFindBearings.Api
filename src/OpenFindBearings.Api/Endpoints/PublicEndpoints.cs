using MediatR;
using Microsoft.AspNetCore.Mvc;
using OpenFindBearings.Api.Extensions;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Application.Queries.Bearings.GetBearingByCode;
using OpenFindBearings.Application.Queries.Bearings.GetBearingInterchanges;
using OpenFindBearings.Application.Queries.Bearings.GetBearingQuery;
using OpenFindBearings.Application.Queries.Bearings.GetHotBearings;
using OpenFindBearings.Application.Queries.Bearings.SearchBearings;
using OpenFindBearings.Application.Queries.BearingTypes.GetAllBearingTypes;
using OpenFindBearings.Application.Queries.Brands.GetAllBrands;
using OpenFindBearings.Application.Queries.Follows.CheckMerchantFollow;
using OpenFindBearings.Application.Queries.MerchantBearings.GetMallFeed;
using OpenFindBearings.Application.Queries.MerchantBearings.GetMallItem;
using OpenFindBearings.Application.Queries.MerchantBearings.GetMerchantBearingsByMerchant;
using OpenFindBearings.Application.Queries.MerchantBearings.GetMerchantsByBearing;
using OpenFindBearings.Application.Queries.Merchants.GetMerchant;
using OpenFindBearings.Application.Queries.Merchants.SearchMerchants;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 公共接口（无需认证）
    /// 提供轴承搜索、详情、商家信息等公开数据访问
    /// </summary>
    public static class PublicEndpoints
    {
        public static void MapPublicEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api")
                .WithTags("公共接口")
                .AllowAnonymous();

            // ============ 登录方式说明 ============

            /// <summary>
            /// 获取登录方式说明
            /// 返回各种登录方式对应的 Token 端点参数，供前端参考
            /// </summary>
            group.MapGet("/login-methods", async ([FromServices] IConfiguration configuration, HttpContext httpContext) =>
            {
                // 改动说明（2026-11-29 修复）：返回的 forgotPassword/resetPassword/register/sendSms 属于 Identity 服务，
                // 原实现给的是本 API 的相对路径，前端据此直连必然 404；改为按 Authentication:Authority 拼绝对地址
                var authority = (configuration["Authentication:Authority"] ?? "https://localhost:7201").TrimEnd('/');
                return ApiResponseHelper.Ok(new
                {
                    tokenEndpoint = "/connect/token",
                    logoutEndpoint = "/connect/logout",
                    forgotPasswordEndpoint = $"{authority}/api/users/forgot-password",
                    resetPasswordEndpoint = $"{authority}/api/users/reset-password",
                    changePasswordEndpoint = $"{authority}/api/users/change-password",
                    sendSmsEndpoint = $"{authority}/api/sms/send",
                    registerEndpoint = $"{authority}/api/users/register",
                    methods = new[]
                    {
                        new { name = "用户名+密码", grantType = "password", parameters = new[] { "username", "password" } },
                        new { name = "手机号+密码", grantType = "password", parameters = new[] { "username (手机号)", "password" } },
                        new { name = "手机号+验证码", grantType = "phone_code", parameters = new[] { "phone_number", "code" } },
                        new { name = "微信登录", grantType = "wechat", parameters = new[] { "code" } },
                        new { name = "刷新令牌", grantType = "refresh_token", parameters = new[] { "refresh_token" } }
                    }
                }, httpContext: httpContext);
            })
            .WithName("GetLoginMethods")
            .WithSummary("获取登录方式说明")
            .WithDescription("返回各种登录方式对应的Token端点参数");

            // ============ 轴承相关接口 ============

            /// <summary>
            /// 轴承搜索
            /// 支持型号、尺寸范围、品牌等多条件搜索
            /// </summary>
            group.MapGet("/bearings/search", async (
                [AsParameters] SearchBearingsQuery query,
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var result = await mediator.Send(query);
                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("SearchBearings")
            .WithSummary("搜索轴承")
            .WithDescription("多条件搜索轴承，支持型号、尺寸范围、品牌等");

            /// <summary>
            /// 热门轴承
            /// 按浏览次数获取热门轴承列表
            /// </summary>
            group.MapGet("/bearings/hot", async (
                IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int count = 10) =>
            {
                var query = new GetHotBearingsQuery
                {
                    Count = count
                };
                var result = await mediator.Send(query);
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetHotBearings")
            .WithSummary("获取热门轴承")
            .WithDescription("按浏览次数获取热门轴承列表");

            /// <summary>
            /// 商城货源流（v2.14.0 商城导购）
            /// 全站在售货源分页，供商城 Tab 商品瀑布流；匿名可访问，图片/型号/品牌/商家公开
            /// 改动说明（v2.21.1）：默认只出认证商家的出售中商品（可联系、可报价），
            ///   未认证/互联网来源数据只在型号详情的参考在售段出现
            /// 改动说明（v2.21.2）：认证过滤固定生效，不再提供 verifiedOnly 查询开关（口径不可被客户端绕过）
            /// </summary>
            group.MapGet("/mall/feed", async (
                [AsParameters] GetMallFeedQuery query,
                IMediator mediator,
                HttpContext httpContext) =>
            {
                // 登录态服务端判定（覆盖查询串，防客户端伪造 IsAuthenticated 拿敏感字段）
                query.IsAuthenticated = httpContext.GetUserId().HasValue;
                var result = await mediator.Send(query);
                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("GetMallFeed")
            .WithSummary("商城货源流")
            .WithDescription("全站在售货源分页，支持关键词/品牌/类型/尺寸/类别过滤与排序");

            /// <summary>
            /// 商城商品详情（v1.59.16）
            /// 商家 x 商品维度的单品详情，供商城卡片点开的商品页使用；匿名可访问。
            /// 可见口径与货源流一致：商品审核通过且出售中、商家有效且已认证，否则 404。
            /// </summary>
            group.MapGet("/mall/items/{id:guid}", async (
                Guid id,
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var detail = await mediator.Send(new GetMallItemQuery(id, IsAuthenticated: httpContext.User?.Identity?.IsAuthenticated == true));
                if (detail is null)
                {
                    return Results.NotFound(new { message = "商品不存在或已下架" });
                }
                return ApiResponseHelper.Ok(detail, httpContext: httpContext);
            })
            .WithName("GetMallItem")
            .WithSummary("商城商品详情")
            .WithDescription("商家 x 商品维度单品详情，含商家摘要、型号/品牌描述与商家实拍图");

            /// <summary>
            /// 轴承详情
            /// 获取轴承详细信息，包括技术参数、在售商家等
            /// </summary>
            group.MapGet("/bearings/{id:guid}", async (
                Guid id,
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var userId = httpContext.GetUserId();
                var sessionId = httpContext.GetSessionId();

                var query = new GetBearingQuery
                {
                    Id = id,
                    UserId = userId,
                    SessionId = sessionId
                };

                var result = await mediator.Send(query);

                if (result == null)
                    return ApiResponseHelper.NotFound("轴承不存在", httpContext);

                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetBearingById")
            .WithSummary("获取轴承详情")
            .WithDescription("获取轴承详细信息，包括技术参数、在售商家等");

            /// <summary>
            /// 通过型号查询轴承
            /// 通过轴承现行代号精确查询轴承信息
            /// </summary>
            group.MapGet("/bearings/by-code/{partNumber}", async (
                string partNumber,
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var query = new GetBearingByCodeQuery 
                { 
                    PartNumber = partNumber 
                };
                var result = await mediator.Send(query);

                return result == null
                    ? ApiResponseHelper.NotFound("轴承型号不存在", httpContext)
                    : ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetBearingByPartNumber")
            .WithSummary("通过型号查询轴承")
            .WithDescription("通过轴承现行代号精确查询轴承信息");

            /// <summary>
            /// 轴承替代品
            /// 获取当前轴承的可替代型号列表
            /// </summary>
            group.MapGet("/bearings/{id:guid}/interchanges", async (
                Guid id,
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var query = new GetBearingInterchangesQuery
                {
                    BearingId = id
                };
                var result = await mediator.Send(query);
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetBearingInterchanges")
            .WithSummary("获取轴承替代品")
            .WithDescription("获取当前轴承的可替代型号列表");

            /// <summary>
            /// 轴承在售商家（反向查询）
            /// 获取销售当前轴承的商家列表，支持在售状态筛选
            /// </summary>
            group.MapGet("/bearings/{id:guid}/merchants", async (
                Guid id,
                IMediator mediator,
                HttpContext httpContext,
                [FromQuery] bool? onlyOnSale = true,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                var query = new GetMerchantsByBearingQuery
                {
                    BearingId = id,
                    OnlyOnSale = onlyOnSale,
                    Page = page,
                    PageSize = pageSize
                };
                var result = await mediator.Send(query);
                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("GetMerchantsByBearing")
            .WithSummary("获取轴承在售商家")
            .WithDescription("获取销售指定轴承的所有商家，可按在售状态筛选");

            // ============ 品牌和类型接口 ============

            /// <summary>
            /// 品牌列表
            /// 获取所有轴承品牌的下拉列表
            /// </summary>
            group.MapGet("/brands", async (
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var query = new GetAllBrandsQuery();
                var result = await mediator.Send(query);
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetAllBrands")
            .WithSummary("获取品牌列表")
            .WithDescription("获取所有轴承品牌的下拉列表");

            /// <summary>
            /// 轴承类型列表
            /// 获取所有轴承类型的下拉列表
            /// </summary>
            group.MapGet("/bearing-types", async (
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var query = new GetAllBearingTypesQuery();
                var result = await mediator.Send(query);
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetAllBearingTypes")
            .WithSummary("获取轴承类型列表")
            .WithDescription("获取所有轴承类型的下拉列表");

            // ============ 商家相关接口 ============

            /// <summary>
            /// 商家搜索
            /// </summary>
            group.MapGet("/merchants/search", async (
                [AsParameters] SearchMerchantsQuery query,
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var result = await mediator.Send(query);
                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("SearchMerchants")
            .WithSummary("搜索商家")
            .WithDescription("多条件搜索商家，支持名称、城市、类型等");

            /// <summary>
            /// 商家详情
            /// 获取商家详细信息，包括基本信息、在售产品等
            /// </summary>
            group.MapGet("/merchants/{id:guid}", async (
                Guid id,
                IMediator mediator,
                HttpContext httpContext) =>
            {
                var currentUserId = httpContext.GetUserId();
                var isAuthenticated = currentUserId.HasValue;  // 获取登录状态

                // 改动说明（v2.6.0 商家主页）：透传 UserId——详情据此输出成员标记/角色/集体任务达成数
                var query = new GetMerchantQuery
                {
                    Id = id,
                    IsAuthenticated = isAuthenticated,
                    UserId = currentUserId
                };
                var result = await mediator.Send(query);

                if (result == null)
                    return ApiResponseHelper.NotFound("商家不存在", httpContext);

                // 改动说明（2026-11-29 修复）：关注状态改由 GetMerchantQueryHandler 直接写入 dto.IsFollowed，
                // 端点不再重复查询后丢弃（此前这段是空转，详情页关注状态恒为 false）
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetMerchantById")
            .WithSummary("获取商家详情")
            .WithDescription("获取商家详细信息，包括基本信息、在售产品等");

            /// <summary>
            /// 商家轴承列表
            /// </summary>
            group.MapGet("/merchants/{id:guid}/bearings", async (
                Guid id,
                IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20,
                [FromQuery] bool? onlyOnSale = true,
                [FromQuery] string? dataSource = null,
                [FromQuery] string? sortBy = null,
                [FromQuery] string? sortOrder = null) =>
            {
                var isAuthenticated = httpContext.GetUserId().HasValue;

                DataSourceType? parsedDataSource = null;
                if (!string.IsNullOrWhiteSpace(dataSource) && Enum.TryParse<DataSourceType>(dataSource, ignoreCase: true, out var ds))
                    parsedDataSource = ds;

                var query = new GetMerchantBearingsByMerchantQuery
                {
                    MerchantId = id,
                    OnlyOnSale = onlyOnSale,
                    DataSource = parsedDataSource,
                    Page = page,
                    PageSize = pageSize,
                    SortBy = sortBy,
                    SortOrder = sortOrder,
                    IsAuthenticated = isAuthenticated
                };

                var result = await mediator.Send(query);
                return ApiResponseHelper.Paged(
                    result.Items.ToList(),
                    result.TotalCount,
                    result.Page,
                    result.PageSize,
                    httpContext
                );
            })
            .WithName("GetMerchantBearings")
            .WithSummary("获取商家轴承列表")
            .WithDescription("获取指定商家销售的所有轴承，可按在售状态筛选");
        }
    }
}