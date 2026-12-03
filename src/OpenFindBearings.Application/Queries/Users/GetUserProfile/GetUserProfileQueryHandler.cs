using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Queries
{
    /// <summary>
    /// 获取当前用户详细信息查询处理器
    /// 包含收藏数、关注数、纠错数等统计信息
    /// </summary>
    public class GetUserProfileQueryHandler : IRequestHandler<GetUserProfileQuery, UserDto?>
    {
        private readonly IUserRepository _userRepository;
        private readonly IMerchantMemberRepository _merchantMemberRepository;
        private readonly IUserBearingFavoriteRepository _favoriteRepository;
        private readonly IUserMerchantFollowRepository _followRepository;
        private readonly ICorrectionRequestRepository _correctionRepository;
        private readonly IUserPreferenceRepository _userPreferenceRepository;
        private readonly ILogger<GetUserProfileQueryHandler> _logger;

        public GetUserProfileQueryHandler(
            IUserRepository userRepository,
            IMerchantMemberRepository merchantMemberRepository,
            IUserBearingFavoriteRepository favoriteRepository,
            IUserMerchantFollowRepository followRepository,
            ICorrectionRequestRepository correctionRepository,
            IUserPreferenceRepository userPreferenceRepository,
            ILogger<GetUserProfileQueryHandler> logger)
        {
            _userRepository = userRepository;
            _merchantMemberRepository = merchantMemberRepository;
            _favoriteRepository = favoriteRepository;
            _followRepository = followRepository;
            _correctionRepository = correctionRepository;
            _userPreferenceRepository = userPreferenceRepository;
            _logger = logger;
        }

        public async Task<UserDto?> Handle(GetUserProfileQuery request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("获取当前用户详细信息: UserId={UserId}", request.UserId);

            var user = await _userRepository.GetByIdWithPermissionsAsync(request.UserId, cancellationToken);
            if (user == null)
            {
                _logger.LogWarning("用户不存在: UserId={UserId}", request.UserId);
                return null;
            }

            var favoriteCount = await _favoriteRepository.CountByUserIdAsync(user.Id, cancellationToken);
            var followCount = await _followRepository.CountByUserIdAsync(user.Id, cancellationToken);
            var corrections = await _correctionRepository.GetByUserAsync(user.Id, cancellationToken);

            // 改动说明：成员关系用于判定 UserType 分档（支持一人多商户）；
            //           不再回填已废弃的 UserDto.MerchantId/MerchantName（商户信息经成员表接口单独获取）
            var members = await _merchantMemberRepository.GetActiveByUserIdAsync(user.Id, cancellationToken);

            var roles = user.UserRoles.Select(ur => ur.Role.Name).ToList();
            var permissions = user.UserRoles
                .SelectMany(ur => ur.Role.RolePermissions)
                .Select(rp => rp.Permission.Name)
                .Distinct()
                .ToList();

            var dto = user.ToDto(roles, permissions);
            dto.FavoriteCount = favoriteCount;
            dto.FollowCount = followCount;
            dto.CorrectionCount = corrections.Count;
            // 改动说明（v1.59.17）：下发默认商户，供移动端商户 Tab 直达与多设备一致
            var preference = await _userPreferenceRepository.GetByUserIdAsync(user.Id, cancellationToken);
            dto.DefaultMerchantId = preference?.DefaultMerchantId;
            // 改动说明（v1.59.33）：下发我的页快捷卡片；null 交前端用默认组合，空数组表示用户清空
            dto.MyGridKeys = ParseGridKeys(preference?.MyGridKeys);
            dto.UserType = user.IsGuest ? "Guest" : (user.IsAdmin ? "Admin" : (members.Count > 0 ? "MerchantStaff" : "Individual"));

            return dto;
        }

        /// <summary>
        /// 解析快捷卡片 JSON（v1.59.33）：空串返回 null（前端用默认组合），
        /// 非法 JSON 同样返回 null，避免脏数据让整个 profile 查询失败
        /// </summary>
        /// <param name="json">UserPreference.MyGridKeys 原始值</param>
        private static List<string>? ParseGridKeys(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json);
            }
            catch (System.Text.Json.JsonException)
            {
                return null;
            }
        }
    }
}
