using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Application.Extensions
{
    /// <summary>
    /// 评价 DTO 映射（v1.0.1）。
    /// 分公开、本人与管理端视图：公开视图匿名脱敏、实名显示昵称脱敏形式；
    /// 本人视图带状态与驳回原因；管理端保留真实昵称便于识别虚假评价。
    /// </summary>
    public static class ReviewExtensions
    {
        /// <summary>
        /// 公开视图：匿名评价不暴露评价人；实名评价显示脱敏昵称（首字 + **）。
        /// </summary>
        /// <param name="review">评价实体</param>
        /// <param name="reviewerName">评价人昵称（批量查询得到，可空）</param>
        public static TradeReviewDto ToPublicDto(this TradeReview review, string? reviewerName = null) => new()
        {
            Id = review.Id,
            MerchantId = review.MerchantId,
            Rating = review.Rating,
            Tags = review.Tags,
            Content = review.Content,
            ReviewerUserId = review.IsAnonymous ? null : review.ReviewerUserId,
            ReviewerDisplayName = review.IsAnonymous ? "匿名用户" : MaskName(reviewerName),
            Status = (int)review.Status,
            PublishedAt = review.PublishedAt,
            MerchantReply = review.MerchantReply,
            MerchantRepliedAt = review.MerchantRepliedAt,
            CreatedAt = review.CreatedAt
        };

        /// <summary>本人视图：带状态与驳回原因</summary>
        public static TradeReviewDto ToOwnerDto(this TradeReview review) => new()
        {
            Id = review.Id,
            MerchantId = review.MerchantId,
            Rating = review.Rating,
            Tags = review.Tags,
            Content = review.Content,
            ReviewerUserId = review.ReviewerUserId,
            ReviewerDisplayName = "我",
            Status = (int)review.Status,
            RejectReason = review.RejectReason,
            PublishedAt = review.PublishedAt,
            MerchantReply = review.MerchantReply,
            MerchantRepliedAt = review.MerchantRepliedAt,
            CreatedAt = review.CreatedAt
        };

        /// <summary>管理端视图：保留真实昵称与评价人标识供审核判断</summary>
        /// <param name="review">评价实体</param>
        /// <param name="reviewerName">评价人昵称（批量查询得到，可空）</param>
        public static TradeReviewDto ToAdminDto(this TradeReview review, string? reviewerName = null) => new()
        {
            Id = review.Id,
            MerchantId = review.MerchantId,
            Rating = review.Rating,
            Tags = review.Tags,
            Content = review.Content,
            ReviewerUserId = review.ReviewerUserId,
            ReviewerDisplayName = review.IsAnonymous
                ? (string.IsNullOrWhiteSpace(reviewerName) ? "匿名用户" : $"{reviewerName}（匿名）")
                : (string.IsNullOrWhiteSpace(reviewerName) ? "平台用户" : reviewerName),
            Status = (int)review.Status,
            RejectReason = review.RejectReason,
            PublishedAt = review.PublishedAt,
            MerchantReply = review.MerchantReply,
            MerchantRepliedAt = review.MerchantRepliedAt,
            CreatedAt = review.CreatedAt
        };

        /// <summary>昵称脱敏：保留首字，其余以 ** 代替；空昵称回落"平台用户"</summary>
        private static string MaskName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "平台用户";
            var trimmed = name.Trim();
            return trimmed.Length <= 1 ? $"{trimmed}**" : $"{trimmed[0]}**";
        }
    }
}