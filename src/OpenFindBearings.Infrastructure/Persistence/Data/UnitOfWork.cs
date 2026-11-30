using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpenFindBearings.Application.Shared.Interfaces;
using OpenFindBearings.Domain.Abstractions;

namespace OpenFindBearings.Infrastructure.Persistence.Data
{
    public class UnitOfWork : IUnitOfWork
    {
        private readonly ApplicationDbContext _context;

        /// <summary>当前活动事务（2026-11-29 修复）：命令行为开启，嵌套命令复用同一事务</summary>
        private IDbContextTransaction? _transaction;

        public UnitOfWork(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }

        /// <summary>开启事务；已在事务内则空操作，避免嵌套命令重复 Begin</summary>
        public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (_transaction != null)
                return;
            _transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        }

        /// <summary>提交并释放事务</summary>
        public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (_transaction == null)
                return;
            await _transaction.CommitAsync(cancellationToken);
            await _transaction.DisposeAsync();
            _transaction = null;
        }

        /// <summary>回滚并释放事务（异常路径）</summary>
        public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (_transaction == null)
                return;
            await _transaction.RollbackAsync(cancellationToken);
            await _transaction.DisposeAsync();
            _transaction = null;
        }

        public IReadOnlyList<INotification> GetDomainEvents()
        {
            // 获取所有有领域事件的实体
            var entities = _context.ChangeTracker
                .Entries<BaseEntity>()
                .Where(x => x.Entity.DomainEvents != null && x.Entity.DomainEvents.Any())
                .Select(x => x.Entity)
                .ToList();

            // 收集所有领域事件
            var domainEvents = entities
                .SelectMany(x => x.DomainEvents)
                .ToList();

            return domainEvents;
        }

        public void ClearDomainEvents()
        {
            var entities = _context.ChangeTracker
                .Entries<BaseEntity>()
                .Select(x => x.Entity)
                .ToList();

            foreach (var entity in entities)
            {
                entity.ClearDomainEvents();
            }
        }
    }
}