using Microsoft.AspNetCore.Mvc;
using OpenFindBearings.Api.Extensions;
using OpenFindBearings.Application.Services;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 内部服务接口（服务端到服务端）：积分扣减与退回，仅供内网受信服务调用。
    /// 仅校验 X-Internal-Token（Internal:ApiToken），不走用户 JWT。
    /// 商品库存由调用方自行管理，本服务不暴露商品内部接口。
    /// </summary>
    public static class InternalEndpoints
    {
        /// <summary>注册内部接口</summary>
        public static void MapInternalEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/internal").AllowAnonymous();

            /// <summary>扣减积分（bizId 幂等）</summary>
            group.MapPost("/points/spend", async ([FromBody] PointsSpendRequest req, HttpContext http,
                [FromServices] IPointsService points) =>
            {
                if (!InternalTokenValid(http)) return Unauthorized();

                try
                {
                    var deducted = await points.DeductAsync(req.UserId, req.SceneType ?? "gift_exchange",
                        req.Amount, req.BizId, "实物礼品兑换", http.RequestAborted);
                    return Results.Ok(new { success = true, data = deducted });
                }
                catch (InvalidOperationException ex)
                {
                    return Results.BadRequest(new { success = false, message = ex.Message });
                }
            })
            .WithName("InternalSpendPoints")
            .WithSummary("扣减积分");

            /// <summary>退回积分（bizId 幂等，重复调用不重复退）</summary>
            group.MapPost("/points/refund", async ([FromBody] PointsRefundRequest req, HttpContext http,
                [FromServices] IPointsService points) =>
            {
                if (!InternalTokenValid(http)) return Unauthorized();

                var refunded = await points.RefundAsync(req.UserId, req.Amount, req.BizId,
                    req.Remark ?? "实物兑换退回", cancellationToken: http.RequestAborted);
                return Results.Ok(new { success = true, data = refunded });
            })
            .WithName("InternalRefundPoints")
            .WithSummary("退回积分");
        }

        /// <summary>
        /// 校验内部令牌：支持令牌集合（Internal:ApiTokens）与旧单值（Internal:ApiToken），
        /// 各调用方持独立令牌，任一命中即通过。
        /// </summary>
        private static bool InternalTokenValid(HttpContext http)
        {
            var configuration = http.RequestServices.GetRequiredService<IConfiguration>();
            var provided = http.Request.Headers["X-Internal-Token"].FirstOrDefault();
            return InternalTokenValidator.IsValid(configuration, provided);
        }

        /// <summary>未授权响应</summary>
        private static IResult Unauthorized()
            => Results.Json(new { success = false, message = "未授权的调用方" }, statusCode: StatusCodes.Status401Unauthorized);
    }

    /// <summary>扣分请求</summary>
    public record PointsSpendRequest(Guid UserId, int Amount, string BizId, string? SceneType);

    /// <summary>退分请求</summary>
    public record PointsRefundRequest(Guid UserId, int Amount, string BizId, string? Remark);
}