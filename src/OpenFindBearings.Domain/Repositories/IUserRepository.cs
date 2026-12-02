using OpenFindBearings.Domain.Aggregates;
using OpenFindBearings.Domain.Specifications;

namespace OpenFindBearings.Domain.Repositories
{
    /// <summary>
    /// 用户仓储接口
    /// </summary>
    public interface IUserRepository
    {
        /// <summary>
        /// 根据ID获取用户
        /// </summary>
        Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// 按 Id 取用户并预加载「角色 → 角色权限 → 权限」三级导航（2026-11-29 修复）。
    /// 权限判定的两个 handler 原先复用 GetByIdAsync（只 Include 到 Role），RolePermissions 因未启用
    /// 延迟加载恒为空集合，非 Admin 角色的权限判定永远为 false；权限类查询必须走本方法。
    /// </summary>
    Task<User?> GetByIdWithPermissionsAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据认证用户ID获取用户
        /// </summary>
        Task<User?> GetByAuthUserIdAsync(string authUserId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据游客会话ID获取用户
        /// </summary>
        Task<User?> GetByGuestSessionIdAsync(string sessionId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取所有管理员
        /// </summary>
        Task<IEnumerable<User>> GetAdminsAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取所有挂了平台角色的用户（含 UserRoles→Role 导航）。
        /// 改动说明（v1.38.0）：Admin 用户列表按 Identity sub 批量合并平台角色徽章用，
        /// 后台角色人数有限全量返回，避免逐行 N+1 查询
        /// </summary>
        Task<IEnumerable<User>> GetUsersWithRolesAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 搜索用户
        /// </summary>
        Task<PagedResult<User>> SearchAsync(
            SearchUserParams searchParams,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 添加用户
        /// </summary>
        Task AddAsync(User user, CancellationToken cancellationToken = default);

        /// <summary>
        /// 更新用户
        /// </summary>
        Task UpdateAsync(User user, CancellationToken cancellationToken = default);

        /// <summary>
        /// 删除用户（软删除）
        /// </summary>
        Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>
        /// 检查用户是否存在
        /// </summary>
        Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>按主键批量读取（v1.0.1 评价列表批量补昵称）</summary>
        Task<List<User>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取指定时间后创建的用户数量
        /// </summary>
        Task<int> GetCountSinceAsync(DateTime since, CancellationToken cancellationToken = default);

        /// <summary>
        /// 注册序号（v2.8.0 G11 限量徽章判定）：该用户是第几位注册的业务用户。
        /// 口径=注册时间（CreatedAt）早于该用户的活跃业务用户数 + 1——注销/匿名化用户不再占用序号，
        /// 窗口按"当前仍在平台注册序列"截断；创站元老等限量徽章据此判定
        /// </summary>
        Task<int> GetRegistrationOrdinalAsync(DateTime registeredAt, CancellationToken cancellationToken = default);

        /// <summary>
        /// 取注销已满冷静期且未匿名化的用户（v2.12.0，匿名化 Job 用）
        /// </summary>
        Task<List<User>> GetDeactivatedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default);

        /// <summary>
        /// 匿名化用户并级联删除个人数据（v2.12.0）：清 PII 落终态 + 删收藏/关注/浏览历史/偏好
        /// </summary>
        Task AnonymizeCascadeAsync(User user, CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取各角色的用户数量分布
        /// </summary>
        Task<Dictionary<string, int>> GetRoleDistributionAsync(CancellationToken cancellationToken = default);
    }
}
