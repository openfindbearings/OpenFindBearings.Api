namespace OpenFindBearings.Domain.Services
{
    /// <summary>
    /// 评价固定标签集（v1.0.0 评价系统）：不给自由文本标签，
    /// 保证前端展示、后端校验、聚合统计共用同一份清单。
    /// </summary>
    public static class ReviewTags
    {
        /// <summary>买家评商家的正面标签</summary>
        public static readonly IReadOnlyList<string> Positive =
        [
            "货真价实",
            "响应及时",
            "沟通顺畅",
            "包装规范",
            "发货快",
            "价格实在"
        ];

        /// <summary>买家评商家的负面标签</summary>
        public static readonly IReadOnlyList<string> Negative =
        [
            "货不对板",
            "应答慢",
            "沟通不畅",
            "包装差",
            "延迟发货"
        ];

        /// <summary>全部合法标签（提交校验用）</summary>
        public static readonly IReadOnlyList<string> All = [.. Positive, .. Negative];

        /// <summary>单条评价最多可选标签数</summary>
        public const int MaxTagsPerReview = 5;
    }
}