using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Application.Commands.Reviews.ReportReview
{
    /// <summary>
    /// 举报评价（v1.0.0 评价系统）：同一用户对同一评价只能举报一次。
    /// </summary>
    public record ReportReviewCommand(Guid UserId, Guid ReviewId, ReviewReportReasonType ReasonType, string? Reason)
        : IRequest, ICommand;
}
