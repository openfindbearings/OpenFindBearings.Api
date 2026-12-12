namespace OpenFindBearings.Application.Services
{
    /// <summary>
    /// 账号合并服务：把第三方静默建的「空号」业务数据迁移到手机号账号。
    /// 只在账号被吸收（openid 转移到手机号账号）后调用，迁移范围限定为低价值个人数据，
    /// 主业务数据（寻货、评价、订单）因门控不会在空号上产生，无需迁移。
    /// </summary>
    public interface IUserAccountMergeService
    {
        /// <summary>
        /// 把来源账号的个人数据迁移到目标账号，冲突项按「保留目标」处理。
        /// </summary>
        /// <param name="fromUserId">被吸收的空号业务用户 ID</param>
        /// <param name="toUserId">接收数据的手机号业务用户 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>迁移的记录数，用于日志与回执</returns>
        Task<int> MergeAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken = default);
    }
}