using Microsoft.EntityFrameworkCore;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Infrastructure.Persistence.Data;
using OpenFindBearings.Infrastructure.Persistence.Extensions;

namespace OpenFindBearings.Infrastructure.Persistence.Repositories
{
    /// <summary>
    /// 买家收货地址仓储实现（v3.3.0）。
    /// </summary>
    public class UserAddressRepository : IUserAddressRepository
    {
        private readonly ApplicationDbContext _context;

        /// <summary>构造函数注入数据库上下文</summary>
        public UserAddressRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <inheritdoc/>
        public Task<List<UserAddress>> GetByUserAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            return _context.Set<UserAddress>()
                .Where(a => a.UserId == userId && a.IsActive)
                .OrderByDescending(a => a.IsDefault)
                .ThenByDescending(a => a.CreatedAt)
                .ToListAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task<UserAddress?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Set<UserAddress>()
                .FirstOrDefaultAsync(a => a.Id == id && a.IsActive, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<int> CountByUserAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            return _context.Set<UserAddress>()
                .CountAsync(a => a.UserId == userId && a.IsActive, cancellationToken);
        }

        /// <inheritdoc/>
        public async Task AddAsync(UserAddress address, CancellationToken cancellationToken = default)
        {
            await _context.Set<UserAddress>().AddAsync(address, cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateAsync(UserAddress address, CancellationToken cancellationToken = default)
        {
            _context.MarkModified(address);
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task RemoveAsync(UserAddress address, CancellationToken cancellationToken = default)
        {
            _context.Set<UserAddress>().Remove(address);
            return Task.CompletedTask;
        }
    }
}