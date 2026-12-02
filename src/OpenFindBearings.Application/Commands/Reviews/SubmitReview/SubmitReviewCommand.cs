using MediatR;
using OpenFindBearings.Application.Behaviors;

namespace OpenFindBearings.Application.Commands.Reviews.SubmitReview
{
    /// <summary>
    /// 提交评价（v1.0.0 评价系统）：买家对已成交商家评分。
    /// </summary>
    /// <param name="UserId">提交人（须为寻货单发布人）</param>
    /// <param name="DemandId">寻货单</param>
    /// <param name="Rating">评分 1~5</param>
    /// <param name="Tags">固定标签</param>
    /// <param name="Content">正文（可空）</param>
    /// <param name="IsAnonymous">是否匿名</param>
    public record SubmitReviewCommand(
        Guid UserId,
        Guid DemandId,
        int Rating,
        List<string>? Tags,
        string? Content,
        bool IsAnonymous) : IRequest<SubmitReviewResult>, ICommand;

    /// <summary>
    /// 提交结果（v1.0.1）：status 为 published / pending / rejected。
    /// 改动说明：高危词命中不再以异常中断——违规次数需要落库，异常会让工作单元回滚把留痕一起丢掉；
    /// 现改为正常返回 rejected，由端点转换为 400，事务先提交违规记录。
    /// </summary>
    /// <param name="ReviewId">评价标识（拒绝时为空）</param>
    /// <param name="Status">published / pending / rejected</param>
    /// <param name="Message">拒绝原因（仅 rejected）</param>
    public record SubmitReviewResult(Guid? ReviewId, string Status, string? Message = null);
}