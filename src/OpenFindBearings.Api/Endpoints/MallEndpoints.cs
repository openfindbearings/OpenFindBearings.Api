using Microsoft.AspNetCore.Mvc;
using OpenFindBearings.Api.Extensions;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Api.Services;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 商城接口：服务权益目录与积分兑换。
    /// 实物商品交易由独立交易服务承接，本模块只处理即时生效的虚拟权益。
    /// </summary>
    public static class MallEndpoints
    {
        /// <summary>注册商城端点</summary>
        public static void MapMallEndpoints(this IEndpointRouteBuilder app)
        {
            // ============ 用户端（登录用户） ============
            var group = app.MapGroup("/api/mall").RequireAuthorization();

            /// <summary>统一货架（轴承货源 + 服务权益），匿名可访问。</summary>
            group.MapGet("/offers", async (
                [FromServices] IOfferRepository offers,
                [FromQuery] int? kind,
                [FromQuery] int? sellerType,
                [FromQuery] string? keyword,
                [FromQuery] int? page,
                [FromQuery] int? pageSize,
                HttpContext httpContext) =>
            {
                var p = page is null or <= 0 ? 1 : page.Value;
                var ps = pageSize is null or <= 0 or > 50 ? 20 : pageSize.Value;
                var (items, total) = await offers.GetPagedAsync(kind, sellerType, keyword, p, ps, httpContext.RequestAborted);
                return ApiResponseHelper.Paged(items.Select(o => new
                {
                    offerId = o.Id,
                    sourceType = (int)o.SourceType,
                    sourceId = o.SourceId,
                    sellerType = (int)o.SellerType,
                    kind = (int)o.Kind,
                    title = o.Title,
                    coverImage = o.CoverImage,
                    cashPrice = o.CashPrice,
                    pointsPrice = o.PointsPrice,
                    stock = o.Stock
                }).ToList(), total, p, ps, httpContext);
            })
            .AllowAnonymous()
            .WithName("GetMallOffers")
            .WithSummary("统一货架");

            /// <summary>服务权益目录：匿名可读，供商城权益 tab 与游客浏览。</summary>
            group.MapGet("/benefits", async (
                [FromServices] IProductRepository products,
                HttpContext httpContext) =>
            {
                var list = await products.GetSellableAsync(httpContext.RequestAborted);
                return ApiResponseHelper.Ok(list.Select(p => new
                {
                    id = p.Id,
                    key = p.Key,
                    name = p.Name,
                    description = p.Description,
                    icon = p.Icon,
                    price = p.PointsPrice,
                    durationHours = p.DurationHours,
                    targetKind = p.TargetKind,
                    stock = p.Stock,
                    soldCount = p.SoldCount,
                    soldOut = !p.HasStock()
                }).ToList(), httpContext: httpContext);
            })
            .AllowAnonymous()
            .WithName("GetMallBenefits")
            .WithSummary("权益目录");

            /// <summary>权益详情：服务类商品详情，匿名可读。</summary>
            group.MapGet("/benefits/{id:guid}", async (
                Guid id,
                [FromServices] IProductRepository products,
                HttpContext httpContext) =>
            {
                var p = await products.GetByIdAsync(id, httpContext.RequestAborted);
                if (p == null || !p.Enabled || !p.IsActive)
                    return ApiResponseHelper.NotFound("权益不存在或已下架", httpContext);
                return ApiResponseHelper.Ok(new
                {
                    id = p.Id,
                    key = p.Key,
                    name = p.Name,
                    description = p.Description,
                    icon = p.Icon,
                    pointsPrice = p.PointsPrice,
                    durationHours = p.DurationHours,
                    targetKind = p.TargetKind,
                    stock = p.Stock,
                    soldCount = p.SoldCount,
                    sellable = p.IsSellable
                }, httpContext: httpContext);
            })
            .AllowAnonymous()
            .WithName("GetMallBenefit")
            .WithSummary("权益详情");

            /// <summary>货架详情：按 OfferId 取单条，匿名可读。</summary>
            group.MapGet("/offers/{id:guid}", async (
                Guid id,
                [FromServices] IOfferRepository offers,
                HttpContext httpContext) =>
            {
                var offer = await offers.GetByIdAsync(id, httpContext.RequestAborted);
                if (offer == null || !offer.Sellable)
                    return ApiResponseHelper.NotFound("货架条目不存在或已下架", httpContext);
                return ApiResponseHelper.Ok(new
                {
                    offerId = offer.Id,
                    sourceType = (int)offer.SourceType,
                    sourceId = offer.SourceId,
                    sellerType = (int)offer.SellerType,
                    kind = (int)offer.Kind,
                    title = offer.Title,
                    coverImage = offer.CoverImage,
                    cashPrice = offer.CashPrice,
                    pointsPrice = offer.PointsPrice,
                    stock = offer.Stock
                }, httpContext: httpContext);
            })
            .AllowAnonymous()
            .WithName("GetMallOffer")
            .WithSummary("货架详情");

            /// <summary>商城目录：生效价 + 库存态 + 当前余额（三态按钮依据）</summary>
            group.MapGet("/items", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMallService mallService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var catalog = await mallService.GetCatalogAsync(currentUser.UserId.Value);
                return ApiResponseHelper.Ok(new
                {
                    items = catalog.Items.Select(i => new
                    {
                        id = i.Id,
                        key = i.Key,
                        name = i.Name,
                        description = i.Description,
                        icon = i.Icon,
                        category = i.Category,
                        price = i.Price,
                        originalPrice = i.OriginalPrice,
                        flashing = i.Flashing,
                        flashEnd = (DateTime?)null,
                        durationHours = i.DurationHours,
                        stock = i.Stock,
                        soldCount = i.SoldCount,
                        soldOut = i.SoldOut,
                        targetKind = i.TargetKind
                    }),
                    balance = catalog.Balance
                }, httpContext: httpContext);
            })
            .WithName("GetMallItems")
            .WithSummary("商城目录")
            .WithDescription("上架虚拟权益列表与当前用户积分余额");

            /// <summary>积分兑换（置顶卡需带 targetRef；requestId 为客户端幂等键）</summary>
            group.MapPost("/redeem", async (
                [FromBody] RedeemRequest req,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMallService mallService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var result = await mallService.RedeemAsync(currentUser.UserId.Value, req.ItemId, req.TargetRef, req.RequestId);
                if (!result.Success)
                    return ApiResponseHelper.BadRequest(result.Message ?? "兑换失败", httpContext: httpContext);

                return ApiResponseHelper.Ok(new
                {
                    orderId = result.OrderId,
                    pointsSpent = result.PointsSpent,
                    pinnedUntil = result.PinnedUntil
                }, "兑换成功", httpContext);
            })
            .WithName("RedeemMallItem")
            .WithSummary("积分兑换")
            .WithDescription("扣积分并自动履约虚拟权益；余额不足/越权/非在售均在扣分前拦截");

            /// <summary>我的兑换订单（时间倒序分页）</summary>
            group.MapGet("/orders", async (
                [FromQuery] int? page,
                [FromQuery] int? pageSize,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMallService mallService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var p = page is null or <= 0 ? 1 : page.Value;
                var ps = pageSize is null or <= 0 or > 50 ? 20 : pageSize.Value;
                var (items, total) = await mallService.GetMyOrdersAsync(currentUser.UserId.Value, p, ps);
                return ApiResponseHelper.Paged(items.Select(o => new
                {
                    id = o.Id,
                    itemKey = o.ItemKey,
                    itemName = o.ItemName,
                    pointsSpent = o.PointsSpent,
                    status = o.Status,
                    remark = o.Remark,
                    createdAt = o.CreatedAt,
                    fulfilledAt = o.FulfilledAt
                }).ToList(), total, p, ps, httpContext);
            })
            .WithName("GetMallOrders")
            .WithSummary("我的兑换订单");

            // ============ Admin 端（目录管理） ============
            var admin = app.MapGroup("/api/admin/mall").RequireAuthorization();

            /// <summary>新增平台服务商品：置顶卡/次数包等，Key 全局唯一、免审直接上架</summary>
            admin.MapPost("/items", async (
                [FromBody] CreateProductRequest req,
                [FromServices] IProductRepository repo,
                [FromServices] OpenFindBearings.Application.Shared.Interfaces.IUnitOfWork unitOfWork,
                [FromServices] OpenFindBearings.Infrastructure.Services.OfferProjectionService projection,
                HttpContext httpContext) =>
            {
                if (string.IsNullOrWhiteSpace(req.Key) || string.IsNullOrWhiteSpace(req.Name))
                    return ApiResponseHelper.BadRequest("商品 Key 与名称必填", httpContext: httpContext);
                if (req.PointPrice < 0 || req.Stock == 0)
                    return ApiResponseHelper.BadRequest("积分价不得为负，库存不得为 0（-1 表示不限）", httpContext: httpContext);
                if (!req.DurationHours.HasValue || req.DurationHours.Value <= 0)
                    return ApiResponseHelper.BadRequest("服务商品须配置有效时长（小时）", httpContext: httpContext);

                var key = req.Key.Trim();
                var all = await repo.GetAllAsync(httpContext.RequestAborted);
                if (all.Any(p => p.Key == key))
                    return ApiResponseHelper.BadRequest("商品 Key 已存在", httpContext: httpContext);

                var product = Product.CreateService(key, req.Name.Trim(), req.Description?.Trim() ?? "",
                    string.IsNullOrWhiteSpace(req.Icon) ? "gift" : req.Icon.Trim(),
                    req.PointPrice, req.DurationHours, req.Stock, req.SortOrder, req.TargetKind);
                await repo.AddAsync(product, httpContext.RequestAborted);
                try
                {
                    await unitOfWork.SaveChangesAsync(httpContext.RequestAborted);
                }
                catch (Microsoft.EntityFrameworkCore.DbUpdateException)
                {
                    // 并发创建同名 Key：唯一索引兜底，转业务错误而不是 500
                    return ApiResponseHelper.BadRequest("商品 Key 已存在", httpContext: httpContext);
                }
                // 货架投影：新建即上架
                await projection.SyncProductAsync(product.Id, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new { id = product.Id }, "已创建", httpContext);
            })
            .WithName("AdminCreateProduct")
            .WithSummary("新增服务商品")
            .RequirePermission("system.manage");

            /// <summary>商品目录全量（含停用）</summary>
            admin.MapGet("/items", async (
                [FromServices] IProductRepository repo,
                HttpContext httpContext) =>
            {
                var items = await repo.GetAllAsync();
                return ApiResponseHelper.Ok(items.Select(i => new
                {
                    id = i.Id,
                    key = i.Key,
                    name = i.Name,
                    description = i.Description,
                    icon = i.Icon,
                    pointsPrice = i.PointsPrice,
                    durationHours = i.DurationHours,
                    stock = i.Stock,
                    soldCount = i.SoldCount,
                    enabled = i.Enabled,
                    sortOrder = i.SortOrder,
                    targetKind = i.TargetKind
                }), httpContext: httpContext);
            })
            .WithName("AdminGetMallItems")
            .WithSummary("商城目录全量")
            .RequirePermission("system.manage");

            /// <summary>编辑商品（价格/库存/时长/上下架/文案/排序；Key 不可改）</summary>
            admin.MapPut("/items/{id:guid}", async (
                Guid id,
                [FromBody] UpdateProductRequest req,
                [FromServices] IProductRepository repo,
                [FromServices] OpenFindBearings.Application.Shared.Interfaces.IUnitOfWork unitOfWork,
                [FromServices] OpenFindBearings.Infrastructure.Services.OfferProjectionService projection,
                HttpContext httpContext) =>
            {
                var item = await repo.GetByIdAsync(id);
                if (item == null)
                    return ApiResponseHelper.NotFound("商品不存在", httpContext);

                item.Update(req.Name, req.Description, req.Icon, req.PointPrice,
                    req.DurationHours, req.Stock, req.Enabled, req.SortOrder, req.TargetKind);
                await repo.UpdateAsync(item);
                // 端点直连仓储不走 MediatR 管道，必须显式提交
                await unitOfWork.SaveChangesAsync(httpContext.RequestAborted);
                // 货架投影：改价/上下架即时同步
                await projection.SyncProductAsync(item.Id, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new { id = item.Id }, "已保存", httpContext);
            })
            .WithName("AdminUpdateMallItem")
            .WithSummary("编辑商城商品")
            .RequirePermission("system.manage");
        }
    }

    /// <summary>兑换请求体（置顶卡需带 targetRef，requestId 为客户端幂等键）</summary>
    public record RedeemRequest(Guid ItemId, Guid? TargetRef, string? RequestId);

    /// <summary>Admin 编辑商品请求体</summary>
    public record UpdateProductRequest(
        string Name, string Description, string Icon, int PointPrice,
        int? DurationHours, int Stock, bool Enabled, int SortOrder, int TargetKind = 1);

    /// <summary>Admin 新增服务商品请求体</summary>
    public record CreateProductRequest(
        string Key, string Name, string? Description, string? Icon,
        int PointPrice, int? DurationHours, int Stock, int SortOrder, int TargetKind = 1);
}