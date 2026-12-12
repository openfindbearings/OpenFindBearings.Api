using MediatR;

namespace OpenFindBearings.Application.Commands.Users.MergeUserAccounts
{
    /// <summary>
    /// 合并账号命令：把第三方静默建的空号合并进当前登录的手机号账号。
    /// 由 BFF 在 bind-social 返回 mergedAuthUserId 后调用，只能合并无手机号的空号。
    /// </summary>
    /// <param name="ToUserId">当前登录账号的业务用户 ID（接收方）</param>
    /// <param name="FromAuthUserId">被吸收空号的认证中心 sub</param>
    public record MergeUserAccountsCommand(Guid ToUserId, string FromAuthUserId) : IRequest<int>;
}