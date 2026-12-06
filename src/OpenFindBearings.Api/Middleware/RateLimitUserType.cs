namespace OpenFindBearings.Api.Middleware
{
    /// <summary>
    /// 限流用户类型常量
    /// 职责：定义限流分档标识，供用户上下文中间件与限流中间件共用，避免两处硬编码字符串不一致
    /// 说明：这些值与 SystemConfigs 中 RateLimit.* 配置项的档位一一对应
    /// </summary>
    public static class RateLimitUserType
    {
        /// <summary>
        /// 未登录游客，对应 RateLimit.Guest.RequestsPerMinute
        /// </summary>
        public const string Guest = "guest";

        /// <summary>
        /// 已登录普通用户，对应 RateLimit.User.RequestsPerMinute
        /// </summary>
        public const string User = "user";

        /// <summary>

        /// <summary>
        /// 商户员工，对应限流字典中的 merchant 档位
        /// </summary>
        public const string Merchant = "merchant";

        /// <summary>
        /// 管理员，对应限流字典中的 admin 档位
        /// </summary>
        public const string Admin = "admin";
    }
}
