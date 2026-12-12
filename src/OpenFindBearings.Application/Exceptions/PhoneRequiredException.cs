namespace OpenFindBearings.Application.Exceptions
{
    /// <summary>
    /// 手机号未绑定异常：主业务（寻货发布、评价提交、商家入驻、接受员工邀请）
    /// 要求账号已绑定手机号，未绑定时抛出。
    /// 由全局异常中间件映射为 HTTP 400 + code=PHONE_REQUIRED，
    /// 前端据此弹出绑定手机号引导并跳转绑定页。
    /// </summary>
    public class PhoneRequiredException : Exception
    {
        /// <summary>
        /// 业务码，前端据此识别并跳转绑定手机号流程
        /// </summary>
        public const string ErrorCode = "PHONE_REQUIRED";

        /// <summary>
        /// 使用默认提示文案构造
        /// </summary>
        public PhoneRequiredException() : base("请先绑定手机号")
        {
        }

        /// <summary>
        /// 使用场景化提示文案构造
        /// </summary>
        /// <param name="message">面向用户的提示，说明当前操作为何需要手机号</param>
        public PhoneRequiredException(string message) : base(message)
        {
        }
    }
}