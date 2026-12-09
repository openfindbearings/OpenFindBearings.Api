using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Corrections
{
    /// <summary>
    /// 纠错目标显示名补齐器
    /// CorrectionRequest 的 TargetType + TargetId 是多态引用（不建外键、不挂导航），
    /// 实体层拿不到目标名称，故列表/详情场景统一由此按类型批量回查补齐 TargetDisplay。
    /// </summary>
    public static class CorrectionTargetResolver
    {
        /// <summary>
        /// 按 TargetType 批量回查轴承型号 / 商家名称，覆盖条目的 TargetDisplay
        /// </summary>
        /// <param name="items">已映射为 DTO 的纠错条目（原地修改）</param>
        /// <param name="bearingRepository">轴承仓储，按 Id 取型号</param>
        /// <param name="merchantRepository">商家仓储，按 Id 批量取名称</param>
        /// <param name="cancellationToken">取消令牌</param>
        public static async Task FillAsync(
            List<CorrectionDto> items,
            IBearingRepository bearingRepository,
            IMerchantRepository merchantRepository,
            CancellationToken cancellationToken = default)
        {
            if (items.Count == 0)
            {
                return;
            }

            // 轴承目标：仓储无批量接口，按去重后的 Id 逐个取（分页量级内可接受）
            foreach (var bearingId in items
                         .Where(i => i.TargetType == "Bearing")
                         .Select(i => i.TargetId)
                         .Distinct())
            {
                var bearing = await bearingRepository.GetByIdAsync(bearingId, cancellationToken);
                if (bearing is null)
                {
                    continue;
                }

                foreach (var item in items.Where(i => i.TargetType == "Bearing" && i.TargetId == bearingId))
                {
                    item.TargetDisplay = bearing.PartNumber;
                }
            }

            // 商家目标：有批量接口，一次取回
            var merchantIds = items
                .Where(i => i.TargetType == "Merchant")
                .Select(i => i.TargetId)
                .Distinct()
                .ToList();

            if (merchantIds.Count == 0)
            {
                return;
            }

            var merchants = await merchantRepository.GetByIdsAsync(merchantIds, cancellationToken);
            var merchantNames = merchants.ToDictionary(m => m.Id, m => m.Name);
            foreach (var item in items.Where(i => i.TargetType == "Merchant" && merchantNames.ContainsKey(i.TargetId)))
            {
                item.TargetDisplay = merchantNames[item.TargetId];
            }
        }
    }
}
