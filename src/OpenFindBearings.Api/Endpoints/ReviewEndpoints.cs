using MediatR;
using Microsoft.AspNetCore.Mvc;
using OpenFindBearings.Api.Extensions;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Api.Services;
using OpenFindBearings.Application.Commands.Reviews.HandleReviewReport;
using OpenFindBearings.Application.Commands.Reviews.ModerateReview;
using OpenFindBearings.Application.Commands.Reviews.ReportReview;
using OpenFindBearings.Application.Commands.Reviews.ImportSensitiveWords;
using OpenFindBearings.Application.Commands.Reviews.SaveSensitiveWord;
using OpenFindBearings.Application.Commands.Reviews.SubmitReview;
using OpenFindBearings.Application.Commands.Reviews.ReplyReview;
using OpenFindBearings.Application.Queries.Reviews.GetAdminReviews;
using OpenFindBearings.Application.Queries.Reviews.GetMerchantReviews;
using OpenFindBearings.Application.Queries.Reviews.GetMyPendingReviews;
using OpenFindBearings.Application.Queries.Reviews.GetMyReviews;
using OpenFindBearings.Application.Queries.Reviews.GetReviewReports;
using OpenFindBearings.Application.Queries.Reviews.GetSensitiveWords;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 评价系统端点（v1.0.0）：用户侧提交/查询/举报，管理端审核/处置/词库维护。
    /// 评价与寻货、成交回执强绑定，故沿用 /api/sourcing 下的需求路径。
    /// </summary>
    public static class ReviewEndpoints
    {
        /// <summary>注册评价相关端点</summary>
        public static void MapReviewEndpoints(this IEndpointRouteBuilder app)
        {
            // 公开：商家已发布评价列表
            var publicGroup = app.MapGroup("/api/merchants");
            publicGroup.MapGet("/{id:guid}/reviews", async (
                Guid id,
                [FromQuery] int? page,
                [FromQuery] int? pageSize,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var (items, total) = await mediator.Send(new GetMerchantReviewsQuery(id, page is null or <= 0 ? 1 : page.Value, pageSize is null or <= 0 ? 20 : pageSize.Value));
                return ApiResponseHelper.Ok(new { items, total }, httpContext: httpContext);
            })
            .AllowAnonymous()
            .WithName("GetMerchantReviews")
            .WithSummary("商家评价列表")
            .WithDescription("已发布的评价，匿名评价不暴露评价人");

            // 用户侧：提交 / 待评价 / 我提交的 / 举报
            var group = app.MapGroup("/api").RequireAuthorization();

            group.MapPost("/sourcing/demands/{id:guid}/reviews", async (
                Guid id,
                [FromBody] SubmitReviewRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var result = await mediator.Send(new SubmitReviewCommand(
                    currentUser.UserId.Value,
                    id,
                    request.Rating,
                    request.Tags,
                    request.Content,
                    request.IsAnonymous));

                // 改动说明（v1.0.1）：高危词拒绝/违规暂停以正常结果返回（违规留痕需先提交），
                // 端点再转换为 400，保持前端"提交失败"提示契约
                if (result.Status == "rejected")
                    return ApiResponseHelper.BadRequest(result.Message ?? "内容不符合社区规范，请修改后重新提交", httpContext: httpContext);

                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("SubmitReview")
            .WithSummary("提交评价")
            .WithDescription("成交回执后评价商家；内容经机审，命中高危词直接拒绝，中低危进人工审核");

            group.MapGet("/sourcing/my/pending-reviews", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var items = await mediator.Send(new GetMyPendingReviewsQuery(currentUser.UserId.Value));
                return ApiResponseHelper.Ok(items, httpContext: httpContext);
            })
            .WithName("GetMyPendingReviews")
            .WithSummary("我的待评价")
            .WithDescription("已成交但尚未评价、仍在窗口期内的寻货单");

            group.MapGet("/me/reviews", async (
                [FromQuery] int? page,
                [FromQuery] int? pageSize,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var (items, total) = await mediator.Send(new GetMyReviewsQuery(currentUser.UserId.Value, page is null or <= 0 ? 1 : page.Value, pageSize is null or <= 0 ? 20 : pageSize.Value));
                return ApiResponseHelper.Ok(new { items, total }, httpContext: httpContext);
            })
            .WithName("GetMyReviews")
            .WithSummary("我提交的评价")
            .WithDescription("含待审与驳回状态，便于查看审核进度");

            group.MapPost("/reviews/{id:guid}/report", async (
                Guid id,
                [FromBody] ReportReviewRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                await mediator.Send(new ReportReviewCommand(
                    currentUser.UserId.Value,
                    id,
                    (ReviewReportReasonType)request.ReasonType,
                    request.Reason));
                return ApiResponseHelper.Ok(new { message = "举报已提交，我们会尽快核查" }, httpContext: httpContext);
            })
            .WithName("ReportReview")
            .WithSummary("举报评价")
            .WithDescription("同一用户对同一评价只能举报一次；达阈值自动转待审");

            // 商家端：回复本商户收到的评价（v1.0.0 评价回复）
            group.MapPost("/merchant/reviews/{id:guid}/reply", async (
                Guid id,
                [FromBody] ReplyReviewRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);
                if (!currentUser.CurrentMerchantId.HasValue)
                    return ApiResponseHelper.BadRequest("请先切换到商户身份", httpContext: httpContext);

                try
                {
                    var result = await mediator.Send(new ReplyReviewCommand(
                        id,
                        currentUser.UserId.Value,
                        currentUser.CurrentMerchantId.Value,
                        request.Content ?? string.Empty));
                    return ApiResponseHelper.Ok(result, httpContext: httpContext);
                }
                catch (InvalidOperationException ex)
                {
                    return ApiResponseHelper.BadRequest(ex.Message, httpContext: httpContext);
                }
            })
            .WithName("ReplyReview")
            .WithSummary("商家回复评价")
            .WithDescription("仅评价所属商户的在职成员可回复；回复公开显示，可覆盖修改以最后一次为准");

            // 管理端：评价审核、举报处理、词库维护
            var admin = app.MapGroup("/api/admin").RequireAuthorization();

            admin.MapGet("/reviews", async (
                [FromQuery] ReviewStatus? status,
                [FromQuery] Guid? merchantId,
                [FromQuery] int? page,
                [FromQuery] int? pageSize,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var (items, total) = await mediator.Send(new GetAdminReviewsQuery(status, merchantId, page is null or <= 0 ? 1 : page.Value, pageSize is null or <= 0 ? 20 : pageSize.Value));
                return ApiResponseHelper.Ok(new { items, total }, httpContext: httpContext);
            })
            .RequirePermission("review.manage")
            .WithName("AdminGetReviews")
            .WithSummary("评价审核列表")
            .WithDescription("可按状态（1 待审 / 2 已发布 / 3 已驳回 / 4 已隐藏 / 5 已删除）与商家过滤");

            admin.MapPost("/reviews/{id:guid}/moderate", async (
                Guid id,
                [FromBody] ModerateReviewRequest request,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                await mediator.Send(new ModerateReviewCommand(id, (ModerateAction)request.Action, request.Reason));
                return ApiResponseHelper.Ok(new { message = "已处理" }, httpContext: httpContext);
            })
            .RequirePermission("review.manage")
            .WithName("AdminModerateReview")
            .WithSummary("处置评价")
            .WithDescription("action：1 通过 / 2 驳回（需原因）/ 3 隐藏 / 4 删除");

            admin.MapGet("/review-reports", async (
                [FromQuery] ReviewReportStatus? status,
                [FromQuery] int? page,
                [FromQuery] int? pageSize,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var (items, total) = await mediator.Send(new GetReviewReportsQuery(status, page is null or <= 0 ? 1 : page.Value, pageSize is null or <= 0 ? 20 : pageSize.Value));
                return ApiResponseHelper.Ok(new { items, total }, httpContext: httpContext);
            })
            .RequirePermission("review.manage")
            .WithName("AdminGetReviewReports")
            .WithSummary("举报队列")
            .WithDescription("举报处理状态：1 待处理 / 2 成立 / 3 不成立");

            admin.MapPost("/review-reports/{id:guid}/handle", async (
                Guid id,
                [FromBody] HandleReportRequest request,
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                await mediator.Send(new HandleReviewReportCommand(id, request.Upheld, currentUser.UserId.Value));
                return ApiResponseHelper.Ok(new { message = "已处理" }, httpContext: httpContext);
            })
            .RequirePermission("review.manage")
            .WithName("AdminHandleReviewReport")
            .WithSummary("处理举报")
            .WithDescription("upheld=true 表示举报成立，同时隐藏被举报评价");

            // 词库维护端点：供管理界面、脚本与集成方直接调用
            admin.MapGet("/sensitive-words", async (
                [FromQuery] SensitiveWordLevel? level,
                [FromQuery] string? keyword,
                [FromQuery] bool? enabled,
                [FromQuery] int? page,
                [FromQuery] int? pageSize,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var (items, total) = await mediator.Send(new GetSensitiveWordsQuery(level, keyword, enabled, page is null or <= 0 ? 1 : page.Value, pageSize is null or <= 0 ? 20 : pageSize.Value));
                var dtos = items.Select(w => new
                {
                    id = w.Id,
                    word = w.Word,
                    level = (int)w.Level,
                    category = w.Category,
                    enabled = w.IsEnabled,
                    remark = w.Remark,
                    createdAt = w.CreatedAt
                });
                return ApiResponseHelper.Ok(new { items = dtos, total }, httpContext: httpContext);
            })
            .RequirePermission("review.manage")
            .WithName("AdminGetSensitiveWords")
            .WithSummary("敏感词分页查询");

            admin.MapPost("/sensitive-words", async (
                [FromBody] SaveSensitiveWordRequest request,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var id = await mediator.Send(new SaveSensitiveWordCommand(
                    null,
                    request.Word,
                    (SensitiveWordLevel)request.Level,
                    request.Category,
                    request.Remark,
                    request.Enabled));
                return ApiResponseHelper.Ok(new { id, message = "已新增" }, httpContext: httpContext);
            })
            .RequirePermission("review.manage")
            .WithName("AdminCreateSensitiveWord")
            .WithSummary("新增敏感词");

            admin.MapPut("/sensitive-words/{id:guid}", async (
                Guid id,
                [FromBody] SaveSensitiveWordRequest request,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var saved = await mediator.Send(new SaveSensitiveWordCommand(
                    id,
                    request.Word,
                    (SensitiveWordLevel)request.Level,
                    request.Category,
                    request.Remark,
                    request.Enabled));
                return ApiResponseHelper.Ok(new { id = saved, message = "已保存" }, httpContext: httpContext);
            })
            .RequirePermission("review.manage")
            .WithName("AdminUpdateSensitiveWord")
            .WithSummary("更新敏感词");

            admin.MapPost("/sensitive-words/import", async (
                [FromBody] ImportSensitiveWordsRequest request,
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var result = await mediator.Send(new ImportSensitiveWordsCommand(request.Items ?? new()));
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .RequirePermission("review.manage")
            .WithName("AdminImportSensitiveWords")
            .WithSummary("批量导入敏感词")
            .WithDescription("逐条校验去重，重复跳过、非法行回报；单次上限 5000 条");
        }
    }

    /// <summary>提交评价请求体</summary>
    public record SubmitReviewRequest(int Rating, List<string>? Tags, string? Content, bool IsAnonymous = true);

    /// <summary>举报请求体</summary>
    public record ReportReviewRequest(int ReasonType, string? Reason);

    /// <summary>处置请求体</summary>
    public record ModerateReviewRequest(int Action, string? Reason);

    /// <summary>处理举报请求体</summary>
    public record HandleReportRequest(bool Upheld);

    /// <summary>敏感词保存请求体</summary>
    public record SaveSensitiveWordRequest(string Word, int Level, string Category, string? Remark, bool? Enabled);

    /// <summary>敏感词批量导入请求体</summary>
    public record ImportSensitiveWordsRequest(List<OpenFindBearings.Application.Commands.Reviews.ImportSensitiveWords.SensitiveWordInput>? Items);

    /// <summary>商家回复评价请求体</summary>
    public record ReplyReviewRequest(string? Content);
}