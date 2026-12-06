using Microsoft.Extensions.Configuration;

namespace OpenFindBearings.Api.Extensions
{
    /// <summary>
    /// 内部服务令牌校验。
    /// 支持令牌集合（Internal:ApiTokens，逗号分隔），兼容旧单值配置（Internal:ApiToken）。
    /// BFF、Admin、交易服务各持一个独立令牌，避免一处泄露波及全部内部接口，也便于单独轮换。
    /// </summary>
    public static class InternalTokenValidator
    {
        /// <summary>
        /// 判断请求头令牌是否属于已配置的内部调用方。
        /// 集合配置优先；集合为空时回退旧单值配置。令牌为空或未配置一律拒绝（fail-closed）。
        /// </summary>
        public static bool IsValid(IConfiguration configuration, string? provided)
        {
            if (string.IsNullOrWhiteSpace(provided))
            {
                return false;
            }

            var multi = configuration["Internal:ApiTokens"];
            if (!string.IsNullOrWhiteSpace(multi))
            {
                foreach (var token in multi.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (string.Equals(token, provided, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
                return false;
            }

            var single = configuration["Internal:ApiToken"];
            return !string.IsNullOrWhiteSpace(single) && string.Equals(single, provided, StringComparison.Ordinal);
        }
    }
}