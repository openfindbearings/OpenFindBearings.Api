using MediatR;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Users.SetMyGridKeys
{
    /// <summary>
    /// 保存我的页快捷卡片处理器（v1.59.33）：格式与数量校验后写入用户偏好（不存在则创建）。
    /// </summary>
    public class SetMyGridKeysCommandHandler : IRequestHandler<SetMyGridKeysCommand, List<string>>
    {
        /// <summary>快捷卡片上限（与前端「我的」页 8 宫格第 8 格固定为「全部功能」对齐）</summary>
        public const int MaxGridKeys = 7;

        /// <summary>功能键格式：小写字母与下划线，长度 1~50</summary>
        private static readonly Regex KeyPattern = new("^[a-z_]{1,50}$", RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

        private readonly IUserPreferenceRepository _userPreferenceRepository;
        private readonly ILogger<SetMyGridKeysCommandHandler> _logger;

        /// <summary>注入用户偏好仓储与日志</summary>
        public SetMyGridKeysCommandHandler(
            IUserPreferenceRepository userPreferenceRepository,
            ILogger<SetMyGridKeysCommandHandler> logger)
        {
            _userPreferenceRepository = userPreferenceRepository;
            _logger = logger;
        }

        /// <summary>
        /// 校验并保存快捷卡片配置：去重保序、上限 7 个、空列表表示清空。
        /// 校验失败抛 InvalidOperationException，由端点转 400。
        /// </summary>
        public async Task<List<string>> Handle(SetMyGridKeysCommand request, CancellationToken cancellationToken)
        {
            var keys = (request.Keys ?? new List<string>())
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => k.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (keys.Count > MaxGridKeys)
            {
                throw new InvalidOperationException($"快捷卡片最多选择 {MaxGridKeys} 个");
            }

            if (keys.Any(k => !KeyPattern.IsMatch(k)))
            {
                throw new InvalidOperationException("快捷卡片包含非法功能键");
            }

            var preference = await _userPreferenceRepository.GetByUserIdAsync(request.UserId, cancellationToken);
            if (preference is null)
            {
                preference = new UserPreference(request.UserId);
                preference.SetMyGridKeys(keys);
                await _userPreferenceRepository.AddAsync(preference, cancellationToken);
            }
            else
            {
                preference.SetMyGridKeys(keys);
                await _userPreferenceRepository.UpdateAsync(preference, cancellationToken);
            }

            _logger.LogInformation("我的页快捷卡片已更新: UserId={UserId}, Count={Count}", request.UserId, keys.Count);
            return keys;
        }
    }
}