using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Shared.Interfaces;

namespace OpenFindBearings.Application.Behaviors
{
    /// <summary>
    /// 工作单元行为 - 自动管理数据库事务和提交
    /// </summary>
    /// <typeparam name="TRequest">请求类型</typeparam>
    /// <typeparam name="TResponse">响应类型</typeparam>
    // 改动说明（2026-11-30）：MediatR 14 的 void 请求（IRequest）不实现 IRequest<TResponse>，
    // 原约束使本行为对 Delete/Update 等无返回命令被跳过（命令返回成功但未保存），
    // 现放宽为与 MediatR 接口一致的 notnull。
    public class UnitOfWorkBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMediator _mediator;
        private readonly ILogger<UnitOfWorkBehavior<TRequest, TResponse>> _logger;

        public UnitOfWorkBehavior(
            IUnitOfWork unitOfWork,
            IMediator mediator,
            ILogger<UnitOfWorkBehavior<TRequest, TResponse>> logger)
        {
            _unitOfWork = unitOfWork;
            _mediator = mediator;
            _logger = logger;
        }

        /// <summary>
        /// 命令执行 + 事务边界（2026-11-29 修复）：此前只做一次 SaveChanges，无事务，
        /// 「先扣积分再建单」这类多步命令失败会留下部分提交；现由 ICommand 统一包事务，
        /// 领域事件改为提交成功后再发布（避免订阅者写库回滚不掉）。
        /// </summary>
        public async Task<TResponse> Handle(
            TRequest request,
            RequestHandlerDelegate<TResponse> next,
            CancellationToken cancellationToken)
        {
            // 查询请求不触发工作单元
            if (request is IQuery)
            {
                return await next();
            }

            var requestName = typeof(TRequest).Name;
            _logger.LogDebug("开始处理命令: {RequestName}", requestName);

            // 只有显式标记 ICommand 的请求才开事务；嵌套命令由 IUnitOfWork 内部复用同一事务
            var useTransaction = request is ICommand;
            if (useTransaction)
                await _unitOfWork.BeginTransactionAsync(cancellationToken);

            try
            {
                // 执行实际的命令处理
                var response = await next();

                // 获取领域事件（在保存之前）
                var domainEvents = _unitOfWork.GetDomainEvents();

                // 保存更改到数据库（在事务内）
                var savedCount = await _unitOfWork.SaveChangesAsync(cancellationToken);

                // 先提交，再发布领域事件：订阅者里的写库若失败也不会把已提交数据回滚成半成品
                if (useTransaction)
                    await _unitOfWork.CommitTransactionAsync(cancellationToken);

                foreach (var domainEvent in domainEvents)
                {
                    await _mediator.Publish(domainEvent, cancellationToken);
                }

                // 清空已发布的事件
                _unitOfWork.ClearDomainEvents();

                _logger.LogDebug(
                    "命令处理完成: {RequestName}, 保存了 {SavedCount} 条更改, 发布了 {EventCount} 个事件",
                    requestName, savedCount, domainEvents.Count);

                return response;
            }
            catch (Exception ex)
            {
                if (useTransaction)
                {
                    try
                    {
                        await _unitOfWork.RollbackTransactionAsync(cancellationToken);
                    }
                    catch (Exception rollbackEx)
                    {
                        _logger.LogError(rollbackEx, "命令回滚失败: {RequestName}", requestName);
                    }
                }

                _logger.LogError(ex, "命令处理失败: {RequestName}", requestName);
                throw;
            }
        }
    }

    /// <summary>
    /// 标记接口：表示只读查询（不会触发 UnitOfWorkBehavior 的事务）
    /// </summary>
    public interface IQuery { }

    /// <summary>
    /// 标记接口：表示写操作（会触发 UnitOfWorkBehavior 的事务）
    /// </summary>
    public interface ICommand { }
}