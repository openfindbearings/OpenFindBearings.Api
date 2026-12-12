using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Users.MergeUserAccounts
{
    /// <summary>
    /// 合并账号命令处理器。
    /// 安全边界：只允许合并「无手机号」的空号，有手机号的账号之间绝不互相合并，
    /// 避免通过绑定第三方身份吞并他人账号。重复调用按幂等处理（已合并直接返回 0）。
    /// </summary>
    public class MergeUserAccountsCommandHandler : IRequestHandler<MergeUserAccountsCommand, int>
    {
        private readonly IUserRepository _userRepository;
        private readonly IUserAccountMergeService _mergeService;
        private readonly ILogger<MergeUserAccountsCommandHandler> _logger;

        /// <summary>注入用户仓储、合并服务与日志</summary>
        public MergeUserAccountsCommandHandler(
            IUserRepository userRepository,
            IUserAccountMergeService mergeService,
            ILogger<MergeUserAccountsCommandHandler> logger)
        {
            _userRepository = userRepository;
            _mergeService = mergeService;
            _logger = logger;
        }

        /// <summary>执行合并：校验来源为空号后迁移个人数据并标记已合并</summary>
        public async Task<int> Handle(MergeUserAccountsCommand request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.FromAuthUserId) || request.ToUserId == Guid.Empty)
            {
                return 0;
            }

            var fromUser = await _userRepository.GetByAuthUserIdAsync(request.FromAuthUserId, cancellationToken);
            if (fromUser == null)
            {
                // 空号从未调用过业务接口时不会存在业务用户，没有数据可迁
                _logger.LogDebug("合并账号: 来源业务用户不存在 AuthUserId={AuthUserId}", request.FromAuthUserId);
                return 0;
            }

            if (fromUser.Id == request.ToUserId || fromUser.IsMerged)
            {
                _logger.LogDebug("合并账号: 已是同一账号或已合并 From={FromUserId}, To={ToUserId}",
                    fromUser.Id, request.ToUserId);
                return 0;
            }

            // 只允许吸收无手机号空号；有手机号的账号之间合并必须走人工处理
            if (!string.IsNullOrWhiteSpace(fromUser.Mobile))
            {
                _logger.LogWarning("合并账号: 来源账号已绑定手机号，拒绝自动合并 From={FromUserId}", fromUser.Id);
                throw new InvalidOperationException("只能合并未绑定手机号的历史账号");
            }

            var moved = await _mergeService.MergeAsync(fromUser.Id, request.ToUserId, cancellationToken);

            fromUser.MarkAsMerged(request.ToUserId);
            await _userRepository.UpdateAsync(fromUser, cancellationToken);

            _logger.LogInformation("合并账号完成: From={FromUserId}, To={ToUserId}, Moved={Moved}",
                fromUser.Id, request.ToUserId, moved);
            return moved;
        }
    }
}