using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Aggregates;

namespace OpenFindBearings.Application.Extensions
{
    public static class BearingExtensions
    {
        public static BearingDto ToDto(this Bearing bearing)
        {
            return new BearingDto
            {
                Id = bearing.Id,
                PartNumber = bearing.PartNumber,
                OldNumber = bearing.OldNumber,
                Description = bearing.Description,
                BearingType = bearing.BearingType,
                InnerDiameter = bearing.Dimensions.InnerDiameter,
                OuterDiameter = bearing.Dimensions.OuterDiameter,
                Width = bearing.Dimensions.Width,
                Weight = bearing.Weight,
                BrandId = bearing.BrandId,
                BrandName = bearing.Brand?.Name ?? string.Empty,
                BrandCountry = bearing.Brand?.Country,
                BearingTypeId = bearing.BearingTypeId,
                BearingTypeName = bearing.BearingType,
                OriginCountry = bearing.OriginCountry,
                Category = bearing.Category.ToString(),
                IsStandard = bearing.IsStandard,
                ViewCount = bearing.ViewCount,
                FavoriteCount = bearing.FavoriteCount,
                Image3DUrl = bearing.Image3DUrl,
                Image2DUrl = bearing.Image2DUrl,
                // 改动说明（v1.6.0 数据可信联动）：下发参数来源，前端据此标注"仅供参考"
                DataSource = bearing.DataSource?.SourceType.ToString(),
                // 改动说明（v1.50.0 下钻筛选）：下发创建时间，Admin 轴承列表据此显示"创建时间"并支持时间下钻核对
                CreatedAt = bearing.CreatedAt,
            IsActive = bearing.IsActive
            };
        }
    }
}