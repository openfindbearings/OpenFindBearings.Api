using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Application.Exceptions;
using System.Text.Json;

namespace OpenFindBearings.Api.Middleware
{
    /// <summary>
    /// 全局异常处理中间件
    /// </summary>
    public class ExceptionHandlingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ExceptionHandlingMiddleware> _logger;

        public ExceptionHandlingMiddleware(
            RequestDelegate next,
            ILogger<ExceptionHandlingMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                await HandleExceptionAsync(context, ex);
            }
        }

        private async Task HandleExceptionAsync(HttpContext context, Exception exception)
        {
            _logger.LogError(exception, "发生未处理异常");

            var response = context.Response;
            response.ContentType = "application/json";

            var problemDetails = new ProblemDetails
            {
                Instance = context.Request.Path,
                Extensions = { ["traceId"] = context.TraceIdentifier }
            };

            switch (exception)
            {
                // 改动说明（2026-11-30）：请求参数缺失/类型不符由框架抛 BadHttpRequestException，
                // 原先落到默认 500「服务器内部错误」，把调用方参数问题误报成服务故障；
                // 改为 400 并透出缺失/非法参数名，便于前端定位
                case BadHttpRequestException badRequest:
                    response.StatusCode = StatusCodes.Status400BadRequest;
                    problemDetails.Title = "请求参数错误";
                    problemDetails.Status = StatusCodes.Status400BadRequest;
                    problemDetails.Detail = badRequest.Message;
                    break;

                case ValidationException validationException:
                    response.StatusCode = StatusCodes.Status400BadRequest;
                    problemDetails.Title = "请求参数验证失败";
                    problemDetails.Status = StatusCodes.Status400BadRequest;
                    problemDetails.Detail = "请检查输入参数";
                    problemDetails.Extensions["errors"] = validationException.Errors
                        .Select(e => new { e.PropertyName, e.ErrorMessage });
                    break;

                case InvalidOperationException invalidOperation:
                    response.StatusCode = StatusCodes.Status400BadRequest;
                    problemDetails.Title = "操作无效";
                    problemDetails.Status = StatusCodes.Status400BadRequest;
                    problemDetails.Detail = invalidOperation.Message;
                    break;

                // 改动说明（2026-12-12 主业务门控）：主业务要求账号绑定手机号时抛出，
                // 返回 400 + code=PHONE_REQUIRED，前端据此弹出绑定手机号引导
                case PhoneRequiredException phoneRequired:
                    response.StatusCode = StatusCodes.Status400BadRequest;
                    problemDetails.Title = "需要绑定手机号";
                    problemDetails.Status = StatusCodes.Status400BadRequest;
                    problemDetails.Detail = phoneRequired.Message;
                    problemDetails.Extensions["code"] = PhoneRequiredException.ErrorCode;
                    break;

                // 改动说明（2026-11-29 修复）：业务用 UnauthorizedAccessException 表达「越权」，
                // 原先一律回 401「请先登录」，已登录用户被误导且前端无法跳转；越权应为 403 并透出原因
                case UnauthorizedAccessException unauthorized:
                    response.StatusCode = StatusCodes.Status403Forbidden;
                    problemDetails.Title = "无权限操作";
                    problemDetails.Status = StatusCodes.Status403Forbidden;
                    problemDetails.Detail = string.IsNullOrWhiteSpace(unauthorized.Message) ? "当前账号无权执行该操作" : unauthorized.Message;
                    break;

                // 真人自助新建撞名但对方商户仍可认领：返回 409 + 结构化 code/existingMerchantId/existingName，
                //   供前端引导"改为认领"（复用 ProblemDetails.Extensions 通道，与 DbUpdateConcurrencyException 同模式）
                case MerchantClaimableConflictException claimableConflict:
                    response.StatusCode = StatusCodes.Status409Conflict;
                    problemDetails.Title = "商户可认领冲突";
                    problemDetails.Status = StatusCodes.Status409Conflict;
                    problemDetails.Detail = claimableConflict.Message;
                    problemDetails.Extensions["code"] = MerchantClaimableConflictException.ErrorCode;
                    problemDetails.Extensions["existingMerchantId"] = claimableConflict.ExistingMerchantId;
                    problemDetails.Extensions["existingName"] = claimableConflict.ExistingName;
                    break;

                // 改动说明：并发审核冲突（另一管理员已先处理该申请）：409 + code，前端提示后自动刷新列表
                case MerchantAlreadyProcessedException alreadyProcessed:
                    response.StatusCode = StatusCodes.Status409Conflict;
                    problemDetails.Title = "申请已被处理";
                    problemDetails.Status = StatusCodes.Status409Conflict;
                    problemDetails.Detail = alreadyProcessed.Message;
                    problemDetails.Extensions["code"] = MerchantAlreadyProcessedException.ErrorCode;
                    problemDetails.Extensions["currentStatus"] = alreadyProcessed.CurrentStatus;
                    break;

                case KeyNotFoundException notFound:
                    response.StatusCode = StatusCodes.Status404NotFound;
                    problemDetails.Title = "资源不存在";
                    problemDetails.Status = StatusCodes.Status404NotFound;
                    problemDetails.Detail = notFound.Message;
                    break;

                // ============ 数据库异常处理 ============

                case DbUpdateConcurrencyException concurrencyException:
                    response.StatusCode = StatusCodes.Status409Conflict;
                    problemDetails.Title = "数据冲突";
                    problemDetails.Status = StatusCodes.Status409Conflict;
                    problemDetails.Detail = "数据已被其他用户修改，请刷新后重试";
                    problemDetails.Extensions["affected_entities"] = concurrencyException.Entries
                        .Select(e => e.Entity.GetType().Name);
                    break;

                case DbUpdateException dbUpdateException:
                    response.StatusCode = StatusCodes.Status400BadRequest;
                    problemDetails.Title = "数据操作失败";
                    problemDetails.Status = StatusCodes.Status400BadRequest;

                    // 检查是否为唯一约束冲突
                    if (IsUniqueConstraintViolation(dbUpdateException))
                    {
                        problemDetails.Detail = "数据已存在，请勿重复添加";
                        problemDetails.Title = "数据重复";
                        problemDetails.Extensions["duplicate"] = true;
                    }
                    else
                    {
                        problemDetails.Detail = "保存数据时发生错误";
                    }

                    // 可选：记录详细的数据库错误信息（但不返回给客户端）
                    _logger.LogWarning(dbUpdateException, "数据库操作失败");
                    break;

                // PostgreSQL 特定异常（如果使用 Npgsql）
                case PostgresException postgresException:
                    response.StatusCode = StatusCodes.Status400BadRequest;
                    problemDetails.Title = "数据库错误";
                    problemDetails.Status = StatusCodes.Status400BadRequest;
                    problemDetails.Detail = PostgreSqlErrorHandler.GetShortFriendlyMessage(postgresException);
                    problemDetails.Extensions["sql_state"] = postgresException.SqlState;
                    break;

                case NpgsqlException:
                    response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    problemDetails.Title = "数据库服务不可用";
                    problemDetails.Status = StatusCodes.Status503ServiceUnavailable;
                    problemDetails.Detail = "数据库连接失败，请稍后重试";
                    break;

                default:
                    response.StatusCode = StatusCodes.Status500InternalServerError;
                    problemDetails.Title = "服务器内部错误";
                    problemDetails.Status = StatusCodes.Status500InternalServerError;
                    problemDetails.Detail = "处理请求时发生错误";
                    break;
            }

            var json = JsonSerializer.Serialize(problemDetails, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });

            await response.WriteAsync(json);
        }

        /// <summary>
        /// 判断异常是否为唯一约束冲突
        /// </summary>
        private bool IsUniqueConstraintViolation(DbUpdateException ex)
        {
            // 检查内部异常
            var innerException = ex.InnerException;

            // PostgreSQL (Npgsql)
            if (innerException is PostgresException pgEx && pgEx.SqlState == "23505")
                return true;

            // 检查异常消息（备选方案）
            if (innerException?.Message?.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true)
                return true;

            return false;
        }
    }
}