using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Api.Services;
using OpenFindBearings.Application.Commands.MerchantBearings.Batch;
using OpenFindBearings.Application.Commands.MerchantBearings.Commands;
using OpenFindBearings.Application.Commands.MerchantBearings.ManageImages;
using OpenFindBearings.Application.Commands.MerchantBearings.PutOnShelf;
using OpenFindBearings.Application.Commands.MerchantBearings.RemoveMerchantBearing;
using OpenFindBearings.Application.Commands.MerchantBearings.Restock;
using OpenFindBearings.Application.Commands.MerchantBearings.SetPriceVisibility;
using OpenFindBearings.Application.Commands.MerchantBearings.TakeOffShelf;
using OpenFindBearings.Application.Commands.MerchantBearings.UpdateMerchantBearing;
using OpenFindBearings.Application.Commands.Merchants.ActivateMerchantMember;
using OpenFindBearings.Application.Commands.Merchants.AddStaff;
using OpenFindBearings.Application.Commands.Merchants.ChangeMerchantMemberRole;
using OpenFindBearings.Application.Commands.Merchants.Commands;
using OpenFindBearings.Application.Commands.Merchants.RemoveStaff;
using OpenFindBearings.Application.Commands.Merchants.StaffInvitationActions;
using OpenFindBearings.Application.Queries.Merchants.PendingStaffInvitations;
using OpenFindBearings.Application.Commands.Merchants.SubmitDocument;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Application.Commands.Merchants.SuspendMerchantMember;
using OpenFindBearings.Application.Queries.MerchantBearings.GetMerchantBearingsByMerchant;
using OpenFindBearings.Application.Queries.Merchants.GetMerchant;
using OpenFindBearings.Application.Queries.Merchants.GetMerchantStaff;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 商家管理接口（需商家角色）
    /// </summary>
    public static class MerchantEndpoints
    {
        public static void MapMerchantEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/merchant")
                .WithTags("商家管理接口")
                .RequireAuthorization("Merchant");

            // ============ 3.1 基础管理 ============

            /// <summary>
            /// 获取店铺信息（商户信息维护页读接口）
            /// </summary>
            group.MapGet("/profile", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                // 改动说明：改用当前商户上下文(X-Merchant-Id)定位，与 PUT /profile 一致。
                //   原用 GetMerchantByUserIdQuery 取"成员列表首个"，多商户下会 A 载入、B 保存，读写错位。
                var result = await GetCurrentMerchantAsync(currentUser, mediator);

                return result == null
                    ? ApiResponseHelper.NotFound("未找到所属商家", httpContext)
                    : ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetMerchantProfile")
            .WithSummary("获取店铺信息")
            .WithDescription("获取当前商户上下文的店铺详细信息（供商户信息维护页编辑回填）");

            /// <summary>
            /// 更新店铺信息（商户信息维护页写接口，需商户管理员）
            /// </summary>
            group.MapPut("/profile", async (
                UpdateMerchantCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                [FromServices] IPermissionService permissionService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                // 改动说明：资料维护锁定为商户管理员专属（对齐成员管理/批量导入端点的 admin 校验）
                var isAdmin = await permissionService.IsMerchantAdmin();
                if (!isAdmin)
                    return ApiResponseHelper.Forbidden("需要商家管理员权限", httpContext);

                var merchant = await GetCurrentMerchantAsync(currentUser, mediator);

                if (merchant == null)
                    return ApiResponseHelper.NotFound("未找到所属商家", httpContext);

                var updateCommand = command with { Id = merchant.Id, UserId = currentUser.UserId.Value };
                await mediator.Send(updateCommand);

                return ApiResponseHelper.Ok("店铺信息更新成功", httpContext);
            })
            .WithName("UpdateMerchantProfile")
            .WithSummary("更新店铺信息")
            .WithDescription("更新当前商户的资料（需商家管理员权限）");

            /// <summary>
            /// 上传商户 Logo（图片文件，仅返回可访问 URL；由维护页保存时随 profile 落库）
            /// </summary>
            group.MapPost("/logo", async (
                IFormFile file,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IPermissionService permissionService,
                [FromServices] IObjectStorageService storage,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                // 改动说明：Logo 属商户资料，上传同样限商户管理员
                var isAdmin = await permissionService.IsMerchantAdmin();
                if (!isAdmin)
                    return ApiResponseHelper.Forbidden("需要商家管理员权限", httpContext);

                if (file == null || file.Length == 0)
                    return ApiResponseHelper.BadRequest("请上传文件", httpContext: httpContext);

                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                // 改动说明（v1.7.1）：扩展名缺失时按 MIME 推断（RN 客户端 multipart 文件名无扩展名）
                var fileExtension = FileUploadHelper.GetSafeExtension(file);
                if (!allowedExtensions.Contains(fileExtension))
                    return ApiResponseHelper.BadRequest("只支持 JPG、PNG、WEBP 图片格式", httpContext: httpContext);

                if (file.Length > 2 * 1024 * 1024)
                    return ApiResponseHelper.BadRequest("图片大小不能超过 2MB", httpContext: httpContext);

                try
                {
                    // 改动说明（v1.5.0）：落盘从直写 wwwroot 改走 IObjectStorageService（生产 MinIO / 开发本地盘），
                    //   key 与 URL 形态不变（uploads/merchants/logo/...），展示层无感；
                    //   仅回相对 URL，DB 写入由维护页保存 profile 时带 logoUrl 完成（null 保留、非空覆盖）
                    using var buffer = new MemoryStream();
                    await file.CopyToAsync(buffer);
                    var fileName = $"{currentUser.UserId.Value:N}_{DateTime.UtcNow:yyyyMMddHHmmss}{fileExtension}";
                    var fileUrl = await storage.UploadAsync(
                        $"uploads/merchants/logo/{fileName}", buffer.ToArray(),
                        FileUploadHelper.ContentTypeFromExtension(fileExtension));
                    return ApiResponseHelper.Ok(new { url = fileUrl, message = "Logo 上传成功" }, httpContext: httpContext);
                }
                catch (Exception ex)
                {
                    return ApiResponseHelper.Problem("Logo 上传失败", ex.Message, httpContext: httpContext);
                }
            })
            .WithName("UploadMerchantLogo")
            .WithSummary("上传商户Logo")
            .WithDescription("上传商户 Logo 图片，返回可访问 URL（需商家管理员权限，保存资料时落库）")
            .DisableAntiforgery();

            /// <summary>
            /// 上传证照材料（v2.7.0 由"上传营业执照"泛化：type 区分执照/授权书/厂房照，绑定当前商户上下文）
            /// </summary>
            group.MapPost("/documents", async (
            IFormFile file,
            [FromForm] int type,
            [FromServices] ICurrentUserService currentUser,
            [FromServices] IPermissionService permissionService,
            [FromServices] IMediator mediator,
            [FromServices] IObjectStorageService storage,
            HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                // 改动说明（2026-11-29 修复）：证照上传缺管理员校验，普通员工可把材料塞进审核队列；
                //   与同文件 profile/logo/staff 端点口径对齐
                if (!await permissionService.IsMerchantAdmin())
                    return ApiResponseHelper.Forbidden("需要商家管理员权限", httpContext);

                if (file == null || file.Length == 0)
                    return ApiResponseHelper.BadRequest("请上传文件", httpContext: httpContext);

                // 改动说明（v2.7.0）：材料类型服务端校验，非法值直接拒
                if (!Enum.IsDefined(typeof(DocumentType), type))
                    return ApiResponseHelper.BadRequest("材料类型无效", httpContext: httpContext);

                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".pdf" };
                // 改动说明（v1.7.1）：扩展名缺失时按 MIME 推断（RN 客户端 multipart 文件名无扩展名）
                var fileExtension = FileUploadHelper.GetSafeExtension(file);
                if (!allowedExtensions.Contains(fileExtension))
                    return ApiResponseHelper.BadRequest("只支持 JPG、PNG、PDF 格式", httpContext: httpContext);

                if (file.Length > 5 * 1024 * 1024)
                    return ApiResponseHelper.BadRequest("文件大小不能超过5MB", httpContext: httpContext);

                try
                {
                    // 改动说明（v2.7.0）：商户定位由"首个成员商户"改为当前商户上下文头 X-Merchant-Id，
                    //   多商户用户换材料不再错绑到第一个商户
                    if (!currentUser.CurrentMerchantId.HasValue)
                        return ApiResponseHelper.BadRequest("请先选择当前商户", httpContext: httpContext);
                    var merchantId = currentUser.CurrentMerchantId.Value;

                    // 改动说明（v1.5.0）：落盘改走 IObjectStorageService（生产 MinIO / 开发本地盘），key/URL 形态不变
                    // 时区规范修复：文件名时间戳统一 UTC（原 DateTime.Now 依赖服务器时区）
                    using var buffer = new MemoryStream();
                    await file.CopyToAsync(buffer);
                    var fileName = $"{merchantId}_{DateTime.UtcNow:yyyyMMddHHmmss}{fileExtension}";
                    var fileUrl = await storage.UploadAsync(
                        $"uploads/documents/{fileName}", buffer.ToArray(),
                        FileUploadHelper.ContentTypeFromExtension(fileExtension));

                    var documentCommand = new SubmitDocumentCommand
                    {
                        MerchantId = merchantId,
                        Type = (DocumentType)type,
                        FileUrl = fileUrl,
                        SubmittedBy = currentUser.UserId.Value
                    };
                    var documentId = await mediator.Send(documentCommand);

                    return ApiResponseHelper.Ok(new
                    {
                        documentId,
                        url = fileUrl,
                        message = $"{Application.DTOs.DocumentRequirements.DisplayName((DocumentType)type)}已提交，等待审核"
                    }, httpContext: httpContext);
                }
                catch (Exception ex)
                {
                    return ApiResponseHelper.Problem(
                        title: "上传失败",
                        detail: ex.Message,
                        httpContext: httpContext
                    );
                }
            })
            .WithName("UploadDocument")
            .WithSummary("上传证照材料")
            .WithDescription("按类型上传商户证照材料（1 营业执照 / 2 品牌授权书 / 3 厂房照片）进入审核队列，绑定 X-Merchant-Id 当前商户")
            .DisableAntiforgery();

            /// <summary>
            /// 当前商户证照材料列表（v2.7.0 新增，商户信息维护页"证照材料"区读自身材料状态）
            /// </summary>
            group.MapGet("/documents", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                // CurrentMerchantId 属性本身已按成员表校验归属（非法/非成员商户为 null）
                if (!currentUser.CurrentMerchantId.HasValue)
                    return ApiResponseHelper.BadRequest("请先选择当前商户", httpContext: httpContext);

                var result = await mediator.Send(new OpenFindBearings.Application.Queries.Admin.GetMerchantDocuments.GetMerchantDocumentsQuery
                {
                    MerchantId = currentUser.CurrentMerchantId.Value
                });
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetMyMerchantDocuments")
            .WithSummary("获取当前商户证照材料")
            .WithDescription("返回当前商户上下文（X-Merchant-Id）的全部证照材料与审核状态");

            /// <summary>
            /// 材料文件纯上传（v2.7.0 新增）：只落盘返回 URL、不建审核记录。
            /// 入驻申请"随单材料"先经此换取 fileUrl，再放入 apply/resubmit/accept 的 documents 数组统一建单；
            /// 入驻后的即时提交仍走 POST /documents（带 type 直接建待审记录）。
            /// </summary>
            group.MapPost("/documents/upload", async (
            IFormFile file,
            [FromServices] ICurrentUserService currentUser,
            [FromServices] IObjectStorageService storage,
            HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                if (file == null || file.Length == 0)
                    return ApiResponseHelper.BadRequest("请上传文件", httpContext: httpContext);

                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".pdf" };
                // 改动说明（v1.7.1）：扩展名缺失时按 MIME 推断（RN 客户端 multipart 文件名无扩展名）
                var fileExtension = FileUploadHelper.GetSafeExtension(file);
                if (!allowedExtensions.Contains(fileExtension))
                    return ApiResponseHelper.BadRequest("只支持 JPG、PNG、PDF 格式", httpContext: httpContext);

                if (file.Length > 5 * 1024 * 1024)
                    return ApiResponseHelper.BadRequest("文件大小不能超过5MB", httpContext: httpContext);

                try
                {
                    // 改动说明（v1.5.0）：预上传同样走 IObjectStorageService，key/URL 形态不变
                    // 时区规范：文件名时间戳统一 UTC
                    using var buffer = new MemoryStream();
                    await file.CopyToAsync(buffer);
                    var fileName = $"pre_{currentUser.UserId.Value:N}_{DateTime.UtcNow:yyyyMMddHHmmss}{fileExtension}";
                    var fileUrl = await storage.UploadAsync(
                        $"uploads/documents/{fileName}", buffer.ToArray(),
                        FileUploadHelper.ContentTypeFromExtension(fileExtension));
                    return ApiResponseHelper.Ok(new { url = fileUrl }, httpContext: httpContext);
                }
                catch (Exception ex)
                {
                    return ApiResponseHelper.Problem(title: "上传失败", detail: ex.Message, httpContext: httpContext);
                }
            })
            .WithName("UploadDocumentFile")
            .WithSummary("材料文件预上传")
            .WithDescription("上传材料图片/PDF 返回可访问 URL（不建审核记录，供入驻申请随单材料先传后提交）")
            .DisableAntiforgery();

            /// <summary>
            /// 获取员工列表
            /// </summary>
            group.MapGet("/staff", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var merchant = await GetCurrentMerchantAsync(currentUser, mediator);

                if (merchant == null)
                    return ApiResponseHelper.NotFound("未找到所属商家", httpContext);

                // 改动说明（v1.5.2）：传当前用户 id 供 DTO 标记 isSelf
                var staffList = await mediator.Send(new GetMerchantStaffQuery(merchant.Id, currentUser.UserId));

                var totalCount = staffList.Count();
                var pagedItems = staffList
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToList();

                return ApiResponseHelper.Paged(
                    pagedItems,
                    totalCount,
                    page,
                    pageSize,
                    httpContext
                );
            })
            .WithName("GetStaffList")
            .WithSummary("获取员工列表")
            .WithDescription("获取当前商家的所有员工列表");

            /// <summary>
            /// 添加员工
            /// </summary>
            group.MapPost("/staff", async (
                AddStaffCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                [FromServices] IPermissionService permissionService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var merchant = await GetCurrentMerchantAsync(currentUser, mediator);

                if (merchant == null)
                    return ApiResponseHelper.NotFound("未找到所属商家", httpContext);

                var isAdmin = await permissionService.IsMerchantAdmin();
                if (!isAdmin)
                {
                    return ApiResponseHelper.Forbidden("需要商家管理员权限", httpContext);
                }

                var addCommand = command with
                {
                    MerchantId = merchant.Id,
                    OperatorId = currentUser.UserId.Value
                };

                var result = await mediator.Send(addCommand);
                // 改动说明（v2.9.0 邀请确认制）：返回真实结果文案（邀请已发送/已是在职成员），
                //   原硬编码"员工添加成功"与静默拉入语义一并废弃
                return ApiResponseHelper.Ok(new { id = result, message = result.Message ?? "邀请已发送，对方同意后加入" }, httpContext: httpContext);
            })
            .WithName("AddStaff")
            .WithSummary("添加员工")
            .WithDescription("添加新员工到当前商家（需商家管理员权限）");

            /// <summary>
            /// 移除员工
            /// </summary>
            group.MapDelete("/staff/{userId:guid}", async (
                Guid userId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                [FromServices] IPermissionService permissionService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var isAdmin = await permissionService.IsMerchantAdmin();
                if (!isAdmin)
                {
                    return ApiResponseHelper.Forbidden("需要商家管理员权限", httpContext);
                }

                var command = new RemoveStaffCommand
                {
                    UserId = userId,
                    OperatorId = currentUser.UserId.Value,
                    MerchantId = currentUser.CurrentMerchantId ?? Guid.Empty
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("员工移除成功", httpContext);
            })
            .WithName("RemoveStaff")
            .WithSummary("移除员工")
            .WithDescription("从当前商家移除员工（需商家管理员权限）");

            /// <summary>
            /// 待我确认的员工邀请列表（v2.9.0 邀请确认制：按 JWT 手机号匹配，登录后商户页横幅消费）
            /// </summary>
            group.MapGet("/staff/invitations/pending", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var items = await mediator.Send(new GetPendingStaffInvitationsQuery { Phone = currentUser.Phone, Email = currentUser.Email });
                return ApiResponseHelper.Ok(items, httpContext: httpContext);
            })
            .WithName("GetPendingStaffInvitations")
            .WithSummary("待我确认的员工邀请")
            .WithDescription("被邀人查看发给自己的待确认商户邀请（按 JWT 手机号匹配）");

            /// <summary>
            /// 接受员工邀请（v2.9.0：建成员行入伙 + 通知发起人；手机号服务端比对防撞领）
            /// </summary>
            group.MapPost("/staff/invitations/{invitationId:guid}/accept", async (
                Guid invitationId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue || string.IsNullOrEmpty(currentUser.AuthUserId))
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                await mediator.Send(new AcceptStaffInvitationCommand
                {
                    InvitationId = invitationId,
                    UserId = currentUser.UserId.Value,
                    AuthUserId = currentUser.AuthUserId,
                    Phone = currentUser.Phone ?? string.Empty,
                    // 改动说明（v2.11.0）：补传 Email——邮箱注册无手机号用户此前无法接受邀请（双路匹配缺一路）
                    Email = currentUser.Email
                });
                return ApiResponseHelper.Ok("已接受邀请，正式加入商户", httpContext: httpContext);
            })
            .WithName("AcceptStaffInvitation")
            .WithSummary("接受员工邀请")
            .WithDescription("被邀人同意加入商户，创建成员行并通知发起人");

            /// <summary>
            /// 拒绝员工邀请（v2.9.0：邀请置 Declined，不建成员行）
            /// </summary>
            group.MapPost("/staff/invitations/{invitationId:guid}/decline", async (
                Guid invitationId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                await mediator.Send(new DeclineStaffInvitationCommand
                {
                    InvitationId = invitationId,
                    // 改动说明（v2.11.0）：补 UserId（核销邀请站内信需要收件人）与 Email（邮箱邀请匹配）
                    UserId = currentUser.UserId.Value,
                    Phone = currentUser.Phone ?? string.Empty,
                    Email = currentUser.Email
                });
                return ApiResponseHelper.Ok("已拒绝邀请", httpContext: httpContext);
            })
            .WithName("DeclineStaffInvitation")
            .WithSummary("拒绝员工邀请")
            .WithDescription("被邀人拒绝商户邀请");

            /// <summary>
            /// 撤销员工邀请（v2.9.0：管理员撤回自己商户发出的待确认邀请，成员列表"已邀请"行操作）
            /// </summary>
            group.MapPost("/staff/invitations/{invitationId:guid}/revoke", async (
                Guid invitationId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                await mediator.Send(new RevokeStaffInvitationCommand
                {
                    InvitationId = invitationId,
                    OperatorId = currentUser.UserId.Value
                });
                return ApiResponseHelper.Ok("邀请已撤销", httpContext: httpContext);
            })
            .WithName("RevokeStaffInvitation")
            .WithSummary("撤销员工邀请")
            .WithDescription("商户管理员撤销待确认的员工邀请（需管理员权限）");

            /// <summary>
            /// 停用成员（管理员离职/异常处置，可恢复）
            /// </summary>
            group.MapPost("/members/{userId:guid}/suspend", async (
                Guid userId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                [FromServices] IPermissionService permissionService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var isAdmin = await permissionService.IsMerchantAdmin();
                if (!isAdmin)
                {
                    return ApiResponseHelper.Forbidden("需要商家管理员权限", httpContext);
                }

                if (!currentUser.CurrentMerchantId.HasValue)
                    return ApiResponseHelper.NotFound("未找到所属商家", httpContext);

                var command = new SuspendMerchantMemberCommand
                {
                    UserId = userId,
                    MerchantId = currentUser.CurrentMerchantId.Value,
                    OperatorId = currentUser.UserId.Value
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("成员已停用", httpContext);
            })
            .WithName("SuspendMerchantMember")
            .WithSummary("停用成员")
            .WithDescription("停用商户成员，立即失去操作权限，可恢复（需商家管理员权限）");

            /// <summary>
            /// 恢复被停用的成员
            /// </summary>
            group.MapPost("/members/{userId:guid}/activate", async (
                Guid userId,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                [FromServices] IPermissionService permissionService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var isAdmin = await permissionService.IsMerchantAdmin();
                if (!isAdmin)
                {
                    return ApiResponseHelper.Forbidden("需要商家管理员权限", httpContext);
                }

                if (!currentUser.CurrentMerchantId.HasValue)
                    return ApiResponseHelper.NotFound("未找到所属商家", httpContext);

                var command = new ActivateMerchantMemberCommand
                {
                    UserId = userId,
                    MerchantId = currentUser.CurrentMerchantId.Value,
                    OperatorId = currentUser.UserId.Value
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("成员已恢复", httpContext);
            })
            .WithName("ActivateMerchantMember")
            .WithSummary("恢复成员")
            .WithDescription("恢复被停用的商户成员（需商家管理员权限）");

            /// <summary>
            /// 变更成员角色（管理员/员工）
            /// </summary>
            group.MapPut("/members/{userId:guid}/role", async (
                Guid userId,
                ChangeMerchantMemberRoleRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                [FromServices] IPermissionService permissionService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var isAdmin = await permissionService.IsMerchantAdmin();
                if (!isAdmin)
                {
                    return ApiResponseHelper.Forbidden("需要商家管理员权限", httpContext);
                }

                if (!currentUser.CurrentMerchantId.HasValue)
                    return ApiResponseHelper.NotFound("未找到所属商家", httpContext);

                var command = new ChangeMerchantMemberRoleCommand
                {
                    UserId = userId,
                    MerchantId = currentUser.CurrentMerchantId.Value,
                    Role = request.Role,
                    OperatorId = currentUser.UserId.Value
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("成员角色已变更", httpContext);
            })
            .WithName("ChangeMerchantMemberRole")
            .WithSummary("变更成员角色")
            .WithDescription("变更商户成员角色（需商家管理员权限）");

            // ============ 3.2 产品管理 ============

            /// <summary>
            /// 获取自家轴承列表
            /// </summary>
            group.MapGet("/bearings", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20,
                [FromQuery] bool? onlyOnSale = null,
                [FromQuery] bool? pendingOnly = null,
                [FromQuery] ListingReviewStatus? reviewStatus = null) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var merchant = await GetCurrentMerchantAsync(currentUser, mediator);

                if (merchant == null)
                    return ApiResponseHelper.NotFound("未找到所属商家", httpContext);

                var query = new GetMerchantBearingsByMerchantQuery
                {
                    MerchantId = merchant.Id,
                    OnlyOnSale = onlyOnSale,
                    PendingOnly = pendingOnly,
                    ReviewStatus = reviewStatus,
                    Page = page,
                    PageSize = pageSize,
                    IsAuthenticated = true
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
            .WithName("GetMyMerchantBearings")
            .WithSummary("获取自家轴承列表")
            .WithDescription("获取当前商家店铺的所有轴承产品");

            /// <summary>
            /// 添加轴承到店铺
            /// </summary>
            group.MapPost("/bearings", async (
                CreateMerchantBearingCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var merchant = await GetCurrentMerchantAsync(currentUser, mediator);

                if (merchant == null)
                    return ApiResponseHelper.NotFound("未找到所属商家", httpContext);

                var createCommand = command with
                {
                    MerchantId = merchant.Id
                };

                var id = await mediator.Send(createCommand);
                // v2.15.0 状态统一：新建落"仓库中"，上架时才提交审核
                return ApiResponseHelper.Ok(new { id, message = "添加成功，已放入仓库中" }, httpContext: httpContext);
            })
            .WithName("CreateMerchantBearing")
            .WithSummary("添加轴承到店铺")
            .WithDescription("添加新的轴承产品到店铺（需要审核）");

            /// <summary>
            /// 更新店铺轴承
            /// </summary>
            group.MapPut("/bearings/{id:guid}", async (
                Guid id,
                UpdateMerchantBearingCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var updateCommand = command with { Id = id, UserId = currentUser.UserId.Value };
                await mediator.Send(updateCommand);

                // v2.15.0 状态统一：编辑已通过商品会重审（变审核中），其余保持原态
                return ApiResponseHelper.Ok("更新成功", httpContext);
            })
            .WithName("UpdateMerchantBearing")
            .WithSummary("更新店铺轴承")
            .WithDescription("更新店铺中轴承的信息（需要审核）");

            /// <summary>
            /// 上传商品实拍图（v2.22.0）：最多 3 张、单张不超过 5MB，首个上传即首图。
            /// 图片只属于本商家的这件商品，不写入轴承主数据图；已通过审核的商品改图后重新送审。
            /// </summary>
            group.MapPost("/bearings/{id:guid}/images", async (
                Guid id,
                IFormFile file,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);
                if (file is null || file.Length == 0)
                    return ApiResponseHelper.BadRequest("请选择要上传的图片", httpContext: httpContext);

                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer);

                var imageUrls = await mediator.Send(new AddMerchantBearingImageCommand
                {
                    Id = id,
                    UserId = currentUser.UserId.Value,
                    Content = buffer.ToArray(),
                    Extension = FileUploadHelper.GetSafeExtension(file)
                });

                return ApiResponseHelper.Ok(new { imageUrls }, "图片已上传", httpContext);
            })
            .WithName("AddMerchantBearingImage")
            .WithSummary("上传商品实拍图")
            .WithDescription("为当前商家的商品上传实拍图（最多 3 张，已上架商品改图需重新审核）")
            .DisableAntiforgery();

            /// <summary>
            /// 删除商品实拍图（v2.22.0）：按图片地址删除，已通过审核的商品删图后重新送审
            /// </summary>
            group.MapDelete("/bearings/{id:guid}/images", async (
                Guid id,
                [FromQuery] string url,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);
                if (string.IsNullOrWhiteSpace(url))
                    return ApiResponseHelper.BadRequest("请提供要删除的图片地址", httpContext: httpContext);

                var imageUrls = await mediator.Send(new RemoveMerchantBearingImageCommand
                {
                    Id = id,
                    UserId = currentUser.UserId.Value,
                    Url = url
                });

                return ApiResponseHelper.Ok(new { imageUrls }, "图片已删除", httpContext);
            })
            .WithName("RemoveMerchantBearingImage")
            .WithSummary("删除商品实拍图")
            .WithDescription("删除当前商家商品的指定实拍图（已上架商品删图需重新审核）");

            /// <summary>
            /// 调整商品实拍图顺序（v2.22.0）：首项即首图，集合必须与现有图片完全一致
            /// </summary>
            group.MapPut("/bearings/{id:guid}/images/order", async (
                Guid id,
                ReorderMerchantBearingImagesRequest body,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var imageUrls = await mediator.Send(new ReorderMerchantBearingImagesCommand
                {
                    Id = id,
                    UserId = currentUser.UserId.Value,
                    Urls = body?.Urls ?? []
                });

                return ApiResponseHelper.Ok(new { imageUrls }, "图片顺序已更新", httpContext);
            })
            .WithName("ReorderMerchantBearingImages")
            .WithSummary("调整商品实拍图顺序")
            .WithDescription("调整当前商家商品实拍图顺序，首项即首图（已上架商品改序需重新审核）");

            /// <summary>
            /// 设置价格可见性
            /// </summary>
            group.MapPut("/bearings/{id:guid}/price-visibility", async (
                Guid id,
                SetPriceVisibilityCommand command,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var updateCommand = command with { MerchantBearingId = id, UserId = currentUser.UserId.Value };
                await mediator.Send(updateCommand);

                return ApiResponseHelper.Ok("价格可见性设置成功", httpContext);
            })
            .WithName("SetPriceVisibility")
            .WithSummary("设置价格可见性")
            .WithDescription("设置产品价格的可见性（Public/LoginRequired）");

            /// <summary>
            /// 上架轴承
            /// </summary>
            group.MapPost("/bearings/{id:guid}/onshelf", async (
                Guid id,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new PutOnShelfCommand
                {
                    MerchantBearingId = id,
                    UserId = currentUser.UserId.Value
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("上架成功", httpContext);
            })
            .WithName("PutOnShelf")
            .WithSummary("上架轴承")
            .WithDescription("上架自家轴承产品");

            /// <summary>
            /// 下架轴承
            /// </summary>
            group.MapPost("/bearings/{id:guid}/offshelf", async (
                Guid id,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new TakeOffShelfCommand
                {
                    MerchantBearingId = id,
                    UserId = currentUser.UserId.Value
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("下架成功", httpContext);
            })
            .WithName("TakeOffShelf")
            .WithSummary("下架轴承")
            .WithDescription("下架自家轴承产品");

            /// <summary>
            /// 置为补货中（v1.36.0 三态）：有该型号暂时缺货——商家列表仍展示带"补货中"徽标
            /// </summary>
            group.MapPost("/bearings/{id:guid}/restock", async (
                Guid id,
                [FromBody] RestockBearingRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new RestockMerchantBearingCommand
                {
                    MerchantBearingId = id,
                    UserId = currentUser.UserId.Value,
                    RestockEta = request.RestockEta
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("已置为补货中", httpContext);
            })
            .WithName("RestockMerchantBearing")
            .WithSummary("置为补货中")
            .WithDescription("商品有型号但暂时缺货时置为补货中（买家侧仍展示带徽标），与上架/下架构成三态");

            /// <summary>
            /// 删除轴承商品（v2.15.0 商家删除）：出售中/补货中禁删（须先下架）；其余状态物理删除
            /// </summary>
            group.MapDelete("/bearings/{id:guid}", async (
                Guid id,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var command = new RemoveMerchantBearingCommand
                {
                    MerchantBearingId = id,
                    UserId = currentUser.UserId.Value
                };
                await mediator.Send(command);

                return ApiResponseHelper.Ok("删除成功", httpContext);
            })
            .WithName("RemoveMerchantBearing")
            .WithSummary("删除轴承商品")
            .WithDescription("删除自家商品；出售中/补货中需先下架，其余状态物理删除");

            /// <summary>
            /// 批量操作商品（v2.23.0）：上架/下架/补货中/按百分比调价/删除，单次最多 100 件。
            /// 逐件返回成功或跳过原因，只有归属不符等整体性问题才整单失败。
            /// pricePreview 为调价预演（不落库），供前端确认前展示调整前后文本。
            /// </summary>
            group.MapPost("/bearings/batch", async (
                BatchMerchantBearingRequest body,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var merchantId = currentUser.CurrentMerchantId;
                if (!merchantId.HasValue)
                    return ApiResponseHelper.BadRequest("未确定当前商户，请先切换商户", httpContext: httpContext);

                if (!TryParseBatchAction(body.Action, out var action))
                    return ApiResponseHelper.BadRequest("不支持的批量操作类型", httpContext: httpContext);

                var command = new BatchMerchantBearingCommand
                {
                    MerchantId = merchantId.Value,
                    UserId = currentUser.UserId.Value,
                    Action = action,
                    Ids = body.Ids ?? [],
                    Percent = body.Percent,
                    RestockEta = body.RestockEta
                };

                var result = await mediator.Send(command, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("BatchMerchantBearings")
            .WithSummary("批量操作商品")
            .WithDescription("批量上架/下架/补货中/按百分比调价/删除，逐件返回结果；单次最多 100 件");

            // 改动说明（v2.17.0 替代品字典化）：删除原"商家报候选"两个端点（POST/GET /merchant/interchanges）——
            //   替代关系回归平台维护的字典；商家参与方式改为对源轴承提交"替代关系"纠错（/api/me/corrections）

        }

        /// <summary>
        /// 解析批量操作动作字符串（大小写不敏感），未知动作返回 false 由端点回 400
        /// </summary>
        private static bool TryParseBatchAction(string? action, out BatchMerchantBearingAction parsed)
        {
            switch (action?.Trim().ToLowerInvariant())
            {
                case "onshelf":
                    parsed = BatchMerchantBearingAction.PutOnShelf;
                    return true;
                case "offshelf":
                    parsed = BatchMerchantBearingAction.TakeOffShelf;
                    return true;
                case "restock":
                    parsed = BatchMerchantBearingAction.Restock;
                    return true;
                case "pricepercent":
                    parsed = BatchMerchantBearingAction.AdjustPrice;
                    return true;
                case "pricepreview":
                    parsed = BatchMerchantBearingAction.PreviewPrice;
                    return true;
                case "delete":
                    parsed = BatchMerchantBearingAction.Delete;
                    return true;
                default:
                    parsed = default;
                    return false;
            }
        }

        /// <summary>
        /// 按当前商户上下文定位商户（一人多商户：X-Merchant-Id 或缺省首个在职成员商户）
        /// 取代原按 User.MerchantId 单值列的定位方式
        /// </summary>
        private static async Task<OpenFindBearings.Application.DTOs.MerchantDetailDto?> GetCurrentMerchantAsync(
            ICurrentUserService currentUser,
            IMediator mediator)
        {
            var merchantId = currentUser.CurrentMerchantId;
            if (!merchantId.HasValue)
                return null;

            var merchant = await mediator.Send(new GetMerchantQuery
            {
                Id = merchantId.Value,
                IsAuthenticated = true,
                // 改动说明（v1.6.0 电话单轨）：传 UserId 供详情判定成员身份、随详情下发自家联系方式
                UserId = currentUser.UserId
            });
            return merchant;
        }
    }

    /// <summary>
    /// 变更成员角色请求体
    /// </summary>
    public record ChangeMerchantMemberRoleRequest(string Role);

    /// <summary>置为补货中请求体（v1.36.0）：预计到货时间自由文本可空</summary>
    public record RestockBearingRequest(string? RestockEta);

/// <summary>调整商品实拍图顺序请求（v2.22.0）：Urls 按目标顺序排列，首项即首图</summary>
public record ReorderMerchantBearingImagesRequest(List<string>? Urls);

/// <summary>
/// 商品批量操作请求（v2.23.0）
/// Action 取值：onshelf / offshelf / restock / pricePercent / pricePreview / delete
/// </summary>
/// <param name="Action">批量动作字符串</param>
/// <param name="Ids">商品关联ID集合（最多 100 件）</param>
/// <param name="Percent">调价幅度（百分比，正数涨、负数降，仅调价动作使用）</param>
/// <param name="RestockEta">补货预计到货时间（仅补货动作使用）</param>
public record BatchMerchantBearingRequest(
    string? Action,
    List<Guid>? Ids,
    decimal? Percent,
    string? RestockEta);
}