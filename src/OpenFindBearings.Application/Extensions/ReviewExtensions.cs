using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Application.Extensions
{
    /// <summary>
    /// 评价 DTO 映射（v1.0.0 评价系统）。
    /// 分公开与本人视图：公开视图匿名脱敏，本人视图带状态与驳回原因。
    /// </summary>
    public static class ReviewExtensions
    {
        /// <summary>公开视图：匿名评价不暴露评价人</summary>
        public static TradeReviewDto ToPublicDto(this TradeReview review) => new()
        {
            Id = review.Id,
            MerchantId = review.MerchantId,
            Rating = review.Rating,
            Tags = review.Tags,
            Content = review.Content,
            ReviewerDisplayName = review.IsAnonymous ? "匿名用户" : "平台用户",
            Status = (int)review.Status,
            PublishedAt = review.PublishedAt,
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
            ReviewerDisplayName = "我",
            Status = (int)review.Status,
            RejectReason = review.RejectReason,
            PublishedAt = review.PublishedAt,
            CreatedAt = review.CreatedAt
        };

        /// <summary>管理端视图：保留全部字段供审核判断</summary>
        public static TradeReviewDto ToAdminDto(this TradeReview review) => new()
        {
            Id = review.Id,
            MerchantId = review.MerchantId,
            Rating = review.Rating,
            Tags = review.Tags,
            Content = review.Content,
            ReviewerDisplayName = review.IsAnonymous ? "匿名用户" : "平台用户",
            Status = (int)review.Status,
            RejectReason = review.RejectReason,
            PublishedAt = review.PublishedAt,
            CreatedAt = review.CreatedAt
        };
    }
}
