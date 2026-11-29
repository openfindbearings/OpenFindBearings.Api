using MediatR;

namespace OpenFindBearings.Application.Shared.Interfaces
{
    public interface IUnitOfWork
    {
        /// <summary>
        /// 保存所有更改
        /// </summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 开启事务（2026-11-29 修复）：UnitOfWorkBehavior 原先只做一次 SaveChanges，没有事务边界，
        /// 导致「先扣积分后建单」这类多步命令部分提交（扣了分没单据）。已有活动事务时为空操作。
        /// </summary>
        Task BeginTransactionAsync(CancellationToken cancellationToken = default);

        /// <summary>提交事务（无活动事务时为空操作）</summary>
        Task CommitTransactionAsync(CancellationToken cancellationToken = default);

        /// <summary>回滚事务（无活动事务时为空操作）</summary>
        Task RollbackTransactionAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取所有领域事件（使用 MediatR 的 INotification）
        /// </summary>
        IReadOnlyList<INotification> GetDomainEvents();

        /// <summary>
        /// 清空领域事件
        /// </summary>
        void ClearDomainEvents();
    }
}