using Microsoft.AspNetCore.Mvc;
using OpenFindBearings.Api.Extensions;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Api.Services;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 商城接口（v2.3.0 商城虚拟权益）：目录浏览/积分兑换/我的订单 + Admin 目录管理。
    /// 一期实装置顶卡履约；兑换走"全量校验→扣分→履约"，履约异常自动退分
    /// </summary>
    public static class MallEndpoints
    {
        /// <summary>
        /// 映射商城端点
        /// </summary>
        public static void MapMallEndpoints(this IEndpointRouteBuilder app)
        {
            // ============ 用户端（登录用户） ============
            var group = app.MapGroup("/api/mall").RequireAuthorization();

            /// <summary>
            /// 统一货架（v3.0.0）：跨轴承货源与商品目录，卡片按 kind 区分，匿名可访问。
            /// </summary>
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
                    priceMode = (int)o.PriceMode,
                    cashPrice = o.CashPrice,
                    pointsPrice = o.PointsPrice,
                    pointsDeductCap = o.PointsDeductCap,
                    stock = o.Stock
                }).ToList(), total, p, ps, httpContext);
            })
            .AllowAnonymous()
            .WithName("GetMallOffers")
            .WithSummary("统一货架");

            /// <summary>
            /// 权益目录（v3.1.0）：可售服务权益与实物礼品，匿名可读，供商城权益 tab 与游客浏览。
            /// </summary>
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
                    // category 与旧商城目录对齐：1=服务权益 / 3=实物礼品
                    category = p.Kind == ProductKind.Service ? 1 : 3,
                    // v3.2.1 商品形态（1=实物礼品 / 2=服务权益），商城与详情页按它区分卡面
                    kind = (int)p.Kind,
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

            /// <summary>
            /// 权益详情（v3.0.0）：服务类商品详情，匿名可读，供商城权益详情页使用。
            /// </summary>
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
                    kind = (int)p.Kind,
                    issuerType = (int)p.IssuerType,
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

            /// <summary>
            /// 货架详情（v3.0.0）：按 OfferId 取单条，匿名可读。
            /// </summary>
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
                    priceMode = (int)offer.PriceMode,
                    cashPrice = offer.CashPrice,
                    pointsPrice = offer.PointsPrice,
                    pointsDeductCap = offer.PointsDeductCap,
                    stock = offer.Stock
                }, httpContext: httpContext);
            })
            .AllowAnonymous()
            .WithName("GetMallOffer")
            .WithSummary("货架详情");

            /// <summary>
            /// 商城目录：生效价（闪购窗口内自动取闪购价）+ 库存态 + 当前余额（三态按钮依据）
            /// </summary>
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
                        // v2.4.0 挂礼："来自 XX 商家"（平台权益为 null）
                        ownerMerchantName = i.OwnerMerchantName,
                        // 改动说明（v2.10.0 商家金 bug 修复）：公开目录此前漏出 targetKind，
                        // 前端 ?? 1 兜底把寻货置顶卡误标"商家金"——置顶对象类型必须透传到展示层
                        targetKind = i.TargetKind
                    }),
                    balance = catalog.Balance
                }, httpContext: httpContext);
            })
            .WithName("GetMallItems")
            .WithSummary("商城目录")
            .WithDescription("上架虚拟权益列表（含闪购价/库存态）与当前用户积分余额");

            /// <summary>
            /// 积分兑换（置顶卡需带 targetRef=MerchantBearingId；requestId 为客户端幂等键）
            /// </summary>
            group.MapPost("/redeem", async (
                [FromBody] RedeemRequest req,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMallService mallService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var result = await mallService.RedeemAsync(currentUser.UserId.Value, req.ItemId, req.TargetRef, req.RequestId, req.UseTreasury);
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

            /// <summary>
            /// 实物礼品兑换（v2.4.0）：收货三件套必填，托管扣分，自兑排除+同址同机月限单前置拦截
            /// </summary>
            group.MapPost("/redeem-gift", async (
                [FromBody] RedeemGiftRequest req,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMallService mallService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var result = await mallService.RedeemGiftAsync(currentUser.UserId.Value, req.ItemId,
                    req.ReceiverName, req.ReceiverPhone, req.ReceiverAddress, req.RequestId, req.AddressId);
                if (!result.Success)
                    return ApiResponseHelper.BadRequest(result.Message ?? "兑换失败", httpContext: httpContext);

                return ApiResponseHelper.Ok(new { orderId = result.OrderId, pointsSpent = result.PointsSpent },
                    "兑换成功，等待商家发货", httpContext);
            })
            .WithName("RedeemMallGift")
            .WithSummary("礼品兑换")
            .WithDescription("实物礼品托管兑换：确认收货或发货 7 天后结算进发布商户金库");

            /// <summary>
            /// 确认收货（买家本人）：结算入商家金库（幂等，月顶超额部分留平台）
            /// </summary>
            group.MapPost("/orders/{id:guid}/confirm-receipt", async (
                Guid id,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMallService mallService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var (ok, message, settled) = await mallService.ConfirmReceiptAsync(currentUser.UserId.Value, id);
                return ok
                    ? ApiResponseHelper.Ok(new { settled }, settled > 0 ? "已确认收货，积分已结算给商家" : "已确认收货", httpContext)
                    : ApiResponseHelper.BadRequest(message ?? "操作失败", httpContext: httpContext);
            })
            .WithName("ConfirmMallReceipt")
            .WithSummary("确认收货");

            /// <summary>
            /// 我的兑换订单（时间倒序分页）
            /// </summary>
            group.MapGet("/orders", async (
                // 改动说明（2026-11-30）：分页参数改可空，避免缺参抛 500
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
                    fulfilledAt = o.FulfilledAt,
                    // v2.4.0 实物礼品物流态（虚拟权益恒 0）
                    shipStatus = o.ShipStatus,
                    shipTracking = o.ShipTracking,
                    shippedAt = o.ShippedAt,
                    receivedAt = o.ReceivedAt
                }).ToList(), total, p, ps, httpContext);
            })
            .WithName("GetMallOrders")
            .WithSummary("我的兑换订单");

            // ============ Admin 端（目录管理，复用 system.manage 免新增权限迁移） ============
            var admin = app.MapGroup("/api/admin/mall").RequireAuthorization();

            /// <summary>新增平台服务商品（v3.0.0）：置顶卡/次数包等，Key 全局唯一、免审直接上架</summary>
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
                // v3.0.0：当前服务类只支持置顶卡（需时长），无时长的服务商品兑换时无法履约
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
                // v3.0.0 货架投影：新建即上架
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
                    kind = (int)i.Kind,
                    pointsPrice = i.PointsPrice,
                    flashPrice = (int?)null,
                    flashStart = (DateTime?)null,
                    flashEnd = (DateTime?)null,
                    durationHours = i.DurationHours,
                    stock = i.Stock,
                    soldCount = i.SoldCount,
                    enabled = i.Enabled,
                    sortOrder = i.SortOrder,
                    // 改动说明（v2.10.0）：置顶对象类型透传给 Admin 列表/编辑表单
                    targetKind = i.TargetKind
                }), httpContext: httpContext);
            })
            .WithName("AdminGetMallItems")
            .WithSummary("商城目录全量")
            .RequirePermission("system.manage");

            /// <summary>编辑商品（价格/闪购窗口/库存/时长/上下架/文案/排序；Key 与类别不可改）</summary>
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
                // 端点直连仓储不走 MediatR 管道，必须显式提交（与积分规则 PUT 同模式）
                await unitOfWork.SaveChangesAsync(httpContext.RequestAborted);
                // v3.0.0 货架投影：改价/上下架即时同步
                await projection.SyncProductAsync(item.Id, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new { id = item.Id }, "已保存", httpContext);
            })
            .WithName("AdminUpdateMallItem")
            .WithSummary("编辑商城商品")
            .RequirePermission("system.manage");

            // ===== v2.4.0 商家挂礼审核定档 + 争议退款（审核线复用 merchant.verify，交易处置复用 merchant.manage） =====

            /// <summary>待审礼品队列（含归属商户名供审核参考）</summary>
            admin.MapGet("/gifts/pending", async (
                [FromServices] IProductRepository repo,
                [FromServices] IMerchantRepository merchants,
                HttpContext httpContext) =>
            {
                var items = await repo.GetPendingAsync();
                var ownerNames = new Dictionary<Guid, string?>();
                foreach (var ownerId in items.Select(i => i.OwnerMerchantId!.Value).Distinct())
                    ownerNames[ownerId] = (await merchants.GetByIdAsync(ownerId))?.Name;
                return ApiResponseHelper.Ok(items.Select(i => new
                {
                    id = i.Id,
                    name = i.Name,
                    description = i.Description,
                    imageKey = i.Icon,
                    stock = i.Stock,
                    ownerMerchantId = i.OwnerMerchantId,
                    ownerMerchantName = i.OwnerMerchantId.HasValue && ownerNames.TryGetValue(i.OwnerMerchantId.Value, out var n) ? n : null,
                    createdAt = i.CreatedAt
                }), httpContext: httpContext);
            })
            .WithName("AdminGetPendingGifts")
            .WithSummary("待审礼品")
            .RequirePermission("merchant.verify");

            /// <summary>
            /// 礼品审核定档：平台敲定积分价（单价封顶防定向转移）并放行上架
            /// </summary>
            admin.MapPost("/gifts/{id:guid}/approve", async (
                Guid id,
                [FromBody] ApproveGiftRequest req,
                [FromServices] IProductRepository repo,
                [FromServices] OpenFindBearings.Domain.Repositories.ISystemConfigRepository configs,
                [FromServices] OpenFindBearings.Application.Shared.Interfaces.IUnitOfWork unitOfWork,
                [FromServices] OpenFindBearings.Infrastructure.Services.OfferProjectionService projection,
                HttpContext httpContext) =>
            {
                var item = await repo.GetByIdAsync(id);
                if (item == null || !item.IsMerchantProduct)
                    return ApiResponseHelper.NotFound("礼品不存在", httpContext);
                if (item.AuditState != ProductAuditState.Pending)
                    return ApiResponseHelper.BadRequest("该礼品不在待审状态", httpContext: httpContext);

                var ceiling = await configs.GetValueAsync<int?>("Business.GiftPriceCeiling", null) ?? 3000;
                if (req.PointPrice <= 0 || req.PointPrice > ceiling)
                    return ApiResponseHelper.BadRequest($"积分价须在 1-{ceiling} 之间（单价封顶防定向转移）", httpContext: httpContext);

                item.PassAudit(req.PointPrice, null);
                await repo.UpdateAsync(item);
                await unitOfWork.SaveChangesAsync(httpContext.RequestAborted);
                // v3.0.0 货架投影：审核通过后同步上架，商城立即可见
                await projection.SyncProductAsync(item.Id, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(message: "已通过并定档", httpContext: httpContext);
            })
            .WithName("AdminApproveMallGift")
            .WithSummary("礼品审核通过")
            .RequirePermission("merchant.verify");

            /// <summary>礼品审核驳回（原因商户可见）</summary>
            admin.MapPost("/gifts/{id:guid}/reject", async (
                Guid id,
                [FromBody] RejectRequest req,
                [FromServices] IProductRepository repo,
                [FromServices] OpenFindBearings.Application.Shared.Interfaces.IUnitOfWork unitOfWork,
                [FromServices] OpenFindBearings.Infrastructure.Services.OfferProjectionService projection,
                HttpContext httpContext) =>
            {
                var item = await repo.GetByIdAsync(id);
                if (item == null || !item.IsMerchantProduct)
                    return ApiResponseHelper.NotFound("礼品不存在", httpContext);
                if (item.AuditState != ProductAuditState.Pending)
                    return ApiResponseHelper.BadRequest("该礼品不在待审状态", httpContext: httpContext);

                item.RejectAudit(string.IsNullOrWhiteSpace(req.Reason) ? "不符合平台挂礼要求" : req.Reason.Trim());
                await repo.UpdateAsync(item);
                await unitOfWork.SaveChangesAsync(httpContext.RequestAborted);
                // v3.0.0 货架投影：驳回即下架
                await projection.SyncProductAsync(item.Id, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(message: "已驳回", httpContext: httpContext);
            })
            .WithName("AdminRejectMallGift")
            .WithSummary("礼品审核驳回")
            .RequirePermission("merchant.verify");

            /// <summary>托管中实物礼品单（待发货/已发货未收货，争议退款队列）</summary>
            admin.MapGet("/orders/escrow", async (
                [FromServices] IProductOrderRepository orders,
                HttpContext httpContext) =>
            {
                var list = await orders.GetEscrowGiftOrdersAsync(100);
                return ApiResponseHelper.Ok(list.Select(o => new
                {
                    id = o.Id,
                    itemName = o.ProductName,
                    pointsSpent = o.PointsSpent,
                    shipStatus = o.ShipStatus,
                    receiverName = o.ReceiverName,
                    receiverPhone = o.ReceiverPhone,
                    createdAt = o.CreatedAt,
                    shippedAt = o.ShippedAt
                }), httpContext: httpContext);
            })
            .WithName("AdminGetMallEscrowOrders")
            .WithSummary("托管礼品单")
            .RequirePermission("merchant.manage");

            /// <summary>争议退款（仅未结算实物单原路退分；已收货单不可反冲）</summary>
            admin.MapPost("/orders/{id:guid}/refund", async (
                Guid id,
                [FromBody] RejectRequest req,
                [FromServices] IMallService mallService,
                HttpContext httpContext) =>
            {
                var (ok, message) = await mallService.RefundDisputeAsync(id, req.Reason ?? "");
                return ok
                    ? ApiResponseHelper.Ok(message: "已退款", httpContext: httpContext)
                    : ApiResponseHelper.BadRequest(message ?? "退款失败", httpContext: httpContext);
            })
            .WithName("AdminRefundMallOrder")
            .WithSummary("礼品订单争议退款")
            .RequirePermission("merchant.manage");
        }
    }

    /// <summary>兑换请求体（useTreasury=true 改从目标商品所属商户金库支出，仅管理员）</summary>
    public record RedeemRequest(Guid ItemId, Guid? TargetRef, string? RequestId, bool UseTreasury = false);

    /// <summary>实物礼品兑换请求体（收货三件套必填，v2.4.0 托管扣款）</summary>
    public record RedeemGiftRequest(Guid ItemId, string ReceiverName, string ReceiverPhone,
        string ReceiverAddress, string? RequestId, Guid? AddressId = null);

    /// <summary>Admin 礼品定档请求体</summary>
    public record ApproveGiftRequest(int PointPrice);

    /// <summary>通用原因请求体（驳回/争议退款）</summary>
    public record RejectRequest(string? Reason);

    /// <summary>Admin 编辑商品请求体（v3.0.0 移除闪购字段）</summary>
    public record UpdateProductRequest(
        string Name, string Description, string Icon, int PointPrice,
        int? DurationHours, int Stock, bool Enabled, int SortOrder,
        // 改动说明（v2.10.0 寻货置顶）：置顶对象类型（1=商品/2=需求）可编辑
        int TargetKind = 1);

    /// <summary>Admin 新增服务商品请求体（v3.0.0）</summary>
    public record CreateProductRequest(
        string Key, string Name, string? Description, string? Icon,
        int PointPrice, int? DurationHours, int Stock, int SortOrder, int TargetKind = 1);
}
