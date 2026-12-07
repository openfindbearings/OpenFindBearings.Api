using MediatR;
using OpenFindBearings.Application.Behaviors;

namespace OpenFindBearings.Application.Commands.Reviews.ReplyReview
{
    /// <summary>
    /// 商家回复评价（v1.0.0 评价回复）：仅评价所属商户的在职成员可回复。
    /// 回复公开显示在评价下方，可覆盖修改以最后一次为准。
    /// </summary>
    /// <param name="ReviewId">评价标识</param>
    /// <param name="UserId">操作人（须为该商户在职成员）</param>
    /// <param name="MerchantId">当前商户上下文</param>
    /// <param name="Content">回复正文（1~200 字）</param>
    public record ReplyReviewCommand(
        Guid ReviewId,
        Guid UserId,
        Guid MerchantId,
        string Content) : IRequest<ReplyReviewResult>, ICommand;

    /// <summary>回复结果：回复正文与时间</summary>
    /// <param name="ReviewId">评价标识</param>
    /// <param name="MerchantReply">回复正文</param>
    /// <param name="MerchantRepliedAt">回复时间（UTC）</param>
    public record ReplyReviewResult(Guid ReviewId, string MerchantReply, DateTime? MerchantRepliedAt);
}