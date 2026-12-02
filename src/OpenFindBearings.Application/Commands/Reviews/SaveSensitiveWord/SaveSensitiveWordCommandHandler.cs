using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services.ContentModeration;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Reviews.SaveSensitiveWord
{
    /// <summary>
    /// 敏感词保存处理器（v1.0.0）：新增校验词条唯一，保存后使审核缓存失效。
    /// </summary>
    public class SaveSensitiveWordCommandHandler : IRequestHandler<SaveSensitiveWordCommand, Guid>
    {
        private readonly ISensitiveWordRepository _wordRepository;
        private readonly IContentModerator _moderator;
        private readonly ILogger<SaveSensitiveWordCommandHandler> _logger;

        /// <summary>注入词库仓储、审核器与日志</summary>
        public SaveSensitiveWordCommandHandler(
            ISensitiveWordRepository wordRepository,
            IContentModerator moderator,
            ILogger<SaveSensitiveWordCommandHandler> logger)
        {
            _wordRepository = wordRepository;
            _moderator = moderator;
            _logger = logger;
        }

        /// <summary>执行保存</summary>
        public async Task<Guid> Handle(SaveSensitiveWordCommand request, CancellationToken cancellationToken)
        {
            var word = request.Word?.Trim();
            if (string.IsNullOrWhiteSpace(word))
                throw new InvalidOperationException("词条不能为空");
            if (word.Length > 100)
                throw new InvalidOperationException("词条长度不能超过 100");
            if (string.IsNullOrWhiteSpace(request.Category))
                throw new InvalidOperationException("分类不能为空");
            if (request.Category.Trim().Length > 50)
                throw new InvalidOperationException("分类长度不能超过 50");
            if (request.Remark is not null && request.Remark.Length > 200)
                throw new InvalidOperationException("备注长度不能超过 200");
            // 改动说明（v1.0.1）：端点是 int 强转枚举，必须在此校验级别，避免非法值入库参与匹配
            if (request.Level is < SensitiveWordLevel.High or > SensitiveWordLevel.Low)
                throw new InvalidOperationException("级别必须为 1（高危）/2（中危）/3（低危）");

            if (request.Id is null)
            {
                var existing = await _wordRepository.GetByWordAsync(word, cancellationToken);
                if (existing is not null) throw new InvalidOperationException("该词条已存在");

                var entity = new SensitiveWord(word, request.Level, request.Category.Trim(), request.Remark);
                if (request.Enabled == false) entity.SetEnabled(false);
                await _wordRepository.AddAsync(entity, cancellationToken);
                _moderator.InvalidateWordCache();
                _logger.LogInformation("敏感词已新增: {Word} Level={Level}", word, request.Level);
                return entity.Id;
            }

            var current = await _wordRepository.GetByIdAsync(request.Id.Value, cancellationToken)
                ?? throw new InvalidOperationException("词条不存在");

            if (!string.Equals(current.Word, word, StringComparison.Ordinal))
            {
                var duplicate = await _wordRepository.GetByWordAsync(word, cancellationToken);
                if (duplicate is not null) throw new InvalidOperationException("该词条已存在");
            }

            current.Update(word, request.Level, request.Category.Trim(), request.Remark);
            if (request.Enabled.HasValue) current.SetEnabled(request.Enabled.Value);
            await _wordRepository.UpdateAsync(current, cancellationToken);
            _moderator.InvalidateWordCache();
            _logger.LogInformation("敏感词已更新: {Word} Level={Level}", word, request.Level);
            return current.Id;
        }
    }
}
