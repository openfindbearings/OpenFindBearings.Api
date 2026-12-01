using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Application.Commands.Reviews.SaveSensitiveWord
{
    /// <summary>
    /// 新增或更新敏感词（v1.0.0）：Id 为空即新增，否则更新。
    /// Enabled 为 null 表示不改启停状态。
    /// </summary>
    public record SaveSensitiveWordCommand(
        Guid? Id,
        string Word,
        SensitiveWordLevel Level,
        string Category,
        string? Remark,
        bool? Enabled) : IRequest<Guid>, ICommand;
}
