using MediatR;
using OpenFindBearings.Application.Behaviors;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Application.Queries.Reviews.GetSensitiveWords
{
    /// <summary>
    /// 敏感词分页查询（v1.0.0 评价系统，管理端）
    /// </summary>
    public record GetSensitiveWordsQuery(SensitiveWordLevel? Level, string? Keyword, bool? Enabled, int Page = 1, int PageSize = 20)
        : IRequest<(List<SensitiveWord> Items, int Total)>, IQuery;
}
