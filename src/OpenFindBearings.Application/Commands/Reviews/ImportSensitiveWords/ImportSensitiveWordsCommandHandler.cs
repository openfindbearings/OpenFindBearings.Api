using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services.ContentModeration;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Reviews.ImportSensitiveWords
{
    /// <summary>
    /// 批量导入处理器（v1.0.0）：按词条去重、校验级别与长度，成功后使审核缓存失效。
    /// </summary>
    public class ImportSensitiveWordsCommandHandler : IRequestHandler<ImportSensitiveWordsCommand, ImportSensitiveWordsResult>
    {
        private readonly ISensitiveWordRepository _wordRepository;
        private readonly IContentModerator _moderator;
        private readonly ILogger<ImportSensitiveWordsCommandHandler> _logger;

        /// <summary>注入词库仓储、审核器与日志</summary>
        public ImportSensitiveWordsCommandHandler(
            ISensitiveWordRepository wordRepository,
            IContentModerator moderator,
            ILogger<ImportSensitiveWordsCommandHandler> logger)
        {
            _wordRepository = wordRepository;
            _moderator = moderator;
            _logger = logger;
        }

        /// <summary>执行导入</summary>
        public async Task<ImportSensitiveWordsResult> Handle(ImportSensitiveWordsCommand request, CancellationToken cancellationToken)
        {
            var items = request.Items ?? new List<SensitiveWordInput>();
            if (items.Count == 0)
                throw new InvalidOperationException("导入内容为空");
            if (items.Count > 5000)
                throw new InvalidOperationException("单次最多导入 5000 条");

            // 改动说明（v1.0.1 修复）：原实现只取启用词条去重，注释却声称停用词也参与，
            // 导入已停用词会撞唯一索引导致整批回滚；现读取全部词条（含停用）参与去重
            var existingWords = (await _wordRepository.GetAllAsync(cancellationToken))
                .Select(w => w.Word);
            var allExisting = new HashSet<string>(existingWords, StringComparer.OrdinalIgnoreCase);

            var toAdd = new List<SensitiveWord>();
            var invalidWords = new List<string>();
            var skipped = 0;

            foreach (var item in items)
            {
                var word = item.Word?.Trim();
                if (string.IsNullOrWhiteSpace(word) || word.Length > 100
                    || item.Level is < 1 or > 3 || string.IsNullOrWhiteSpace(item.Category))
                {
                    invalidWords.Add(item.Word ?? "(空)");
                    continue;
                }

                if (!allExisting.Add(word))
                {
                    skipped++;
                    continue;
                }

                toAdd.Add(new SensitiveWord(word, (SensitiveWordLevel)item.Level, item.Category.Trim(), item.Remark));
            }

            if (toAdd.Count > 0)
            {
                await _wordRepository.AddRangeAsync(toAdd, cancellationToken);
                _moderator.InvalidateWordCache();
            }

            _logger.LogInformation("敏感词批量导入: 新增={Created} 跳过={Skipped} 非法={Invalid}",
                toAdd.Count, skipped, invalidWords.Count);

            return new ImportSensitiveWordsResult(toAdd.Count, skipped, invalidWords.Count, invalidWords);
        }
    }
}
