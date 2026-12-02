using MediatR;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Reviews.GetSensitiveWords
{
    /// <summary>
    /// 敏感词查询处理器（v1.0.0）：直接返回实体供管理界面展示与编辑。
    /// </summary>
    public class GetSensitiveWordsQueryHandler : IRequestHandler<GetSensitiveWordsQuery, (List<SensitiveWord> Items, int Total)>
    {
        private readonly ISensitiveWordRepository _wordRepository;

        /// <summary>注入词库仓储</summary>
        public GetSensitiveWordsQueryHandler(ISensitiveWordRepository wordRepository) => _wordRepository = wordRepository;

        /// <summary>执行查询</summary>
        public Task<(List<SensitiveWord> Items, int Total)> Handle(GetSensitiveWordsQuery request, CancellationToken cancellationToken)
            => _wordRepository.GetPagedAsync(
                request.Level,
                request.Keyword,
                request.Enabled,
                request.Page < 1 ? 1 : request.Page,
                request.PageSize is < 1 or > 200 ? 20 : request.PageSize,
                cancellationToken);
    }
}
