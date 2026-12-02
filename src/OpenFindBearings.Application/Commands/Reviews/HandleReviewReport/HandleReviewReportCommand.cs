using MediatR;
using OpenFindBearings.Application.Behaviors;

namespace OpenFindBearings.Application.Commands.Reviews.HandleReviewReport
{
    /// <summary>
    /// 处理举报（v1.0.0 评价系统）：upheld=true 表示举报成立，
    /// 成立时同时把评价隐藏，避免只标记不改可见性。
    /// </summary>
    public record HandleReviewReportCommand(Guid ReportId, bool Upheld, Guid OperatorId) : IRequest, ICommand;
}
