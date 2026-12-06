using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Domain.Repositories
{
    /// <summary>
    /// 买家收货地址仓储（v3.3.0）：地址簿 CRUD 与默认地址唯一性维护。
    /// </summary>
    public interface IUserAddressRepository
    {
        /// <summary>我的地址列表（默认置顶、时间倒序）</summary>
        Task<List<UserAddress>> GetByUserAsync(Guid userId, CancellationToken cancellationToken = default);

        /// <summary>按 ID 取（编辑/删除/设默认前校验归属）</summary>
        Task<UserAddress?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>用户地址数量（上限 20 校验）</summary>
        Task<int> CountByUserAsync(Guid userId, CancellationToken cancellationToken = default);

        /// <summary>新增（不提交，由工作单元统一保存）</summary>
        Task AddAsync(UserAddress address, CancellationToken cancellationToken = default);

        /// <summary>标记更新</summary>
        Task UpdateAsync(UserAddress address, CancellationToken cancellationToken = default);

        /// <summary>删除（地址簿为私有数据，硬删除）</summary>
        Task RemoveAsync(UserAddress address, CancellationToken cancellationToken = default);
    }
}