using MediatR;
using OpenFindBearings.Application.Behaviors;

namespace OpenFindBearings.Application.Commands.Reviews.ModerateReview
{
    /// <summary>
    /// 管理端评价处置动作（v1.0.0 评价系统）
    /// </summary>
    public enum ModerateAction
    {
        /// <summary>审核通过</summary>
        Approve = 1,

        /// <summary>驳回（需原因）</summary>
        Reject = 2,

        /// <summary>隐藏</summary>
        Hide = 3,

        /// <summary>删除（软删）</summary>
        Remove = 4
    }

    /// <summary>
    /// 评价处置（v1.0.0）：通过 / 驳回 / 隐藏 / 删除。
    /// </summary>
    public record ModerateReviewCommand(Guid ReviewId, ModerateAction Action, string? Reason)
        : IRequest, ICommand;
}
