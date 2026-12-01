using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Application.Commands.Reviews.ImportSensitiveWords
{
    /// <summary>
    /// 单条待导入词条（v1.0.0）
    /// </summary>
    public record SensitiveWordInput(string Word, int Level, string Category, string? Remark);

    /// <summary>
    /// 批量导入敏感词（v1.0.0）：逐条校验后一次性写入，重复词与非法行跳过并回报。
    /// 用于部署方按所在地法规导入涉政/暴恐/色情/违禁/赌博诈骗等分类词表。
    /// </summary>
    public record ImportSensitiveWordsCommand(List<SensitiveWordInput> Items)
        : IRequest<ImportSensitiveWordsResult>, ICommand;

    /// <summary>
    /// 导入结果（v1.0.0）：新增数、跳过数、非法数与非法词条清单
    /// </summary>
    public record ImportSensitiveWordsResult(int Created, int Skipped, int Invalid, List<string> InvalidWords);
}
