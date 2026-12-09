using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Application.Extensions
{
    public static class CorrectionExtensions
    {
        // 改动说明（v2.13.2 标签收敛）：删除本地 PascalCase FieldDisplayNames（与库中 camelCase 字段名
        //   永不匹配、恒回退原值），统一走 Domain.CorrectionFieldLabels
        public static CorrectionDto ToDto(this CorrectionRequest correction)
        {
            // 修复说明：多态目标已不再挂 Bearing/Merchant 导航（TargetId 双外键导致插入必失败），
            // 这里退化为 Id 兜底；列表场景的目标显示名由查询处理器按 TargetType 批量回查覆盖。
            var targetDisplay = correction.TargetId.ToString();

            return new CorrectionDto
            {
                Id = correction.Id,
                TargetType = correction.TargetType,
                TargetId = correction.TargetId,
                TargetDisplay = targetDisplay,
                FieldName = correction.FieldName,
                FieldDisplayName = CorrectionFieldLabels.Label(correction.TargetType, correction.FieldName),
                OriginalValue = correction.OriginalValue,
                SuggestedValue = correction.SuggestedValue,
                Reason = correction.Reason,
                SubmittedBy = correction.SubmittedBy,
                SubmitterName = correction.Submitter?.Nickname ?? "未知用户",
                SubmittedAt = correction.SubmittedAt,
                Status = correction.Status.ToString(),
                ReviewedBy = correction.ReviewedBy,
                ReviewerName = correction.Reviewer?.Nickname,
                ReviewedAt = correction.ReviewedAt,
                ReviewComment = correction.ReviewComment
            };
        }
    }
}