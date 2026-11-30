using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Application.Extensions;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Queries.Bearings.GetBearingByCode
{
    /// <summary>
    /// 按型号（现行代号）精确查询轴承详情的处理器。
    /// 用于扫码、外部链接、型号直达等按代号进入详情页的场景。
    /// </summary>
    public class GetBearingByCodeQueryHandler : IRequestHandler<GetBearingByCodeQuery, BearingDetailDto?>
    {
        private readonly IBearingRepository _bearingRepository;
        // 改动说明（品牌与类型资料完善）：详情页需要品牌/类型档案
        private readonly IBrandRepository _brandRepository;
        private readonly IBearingTypeRepository _bearingTypeRepository;
        private readonly ILogger<GetBearingByCodeQueryHandler> _logger;

        /// <summary>
        /// 构造处理器，注入轴承、品牌、类型仓储与日志。
        /// </summary>
        public GetBearingByCodeQueryHandler(
            IBearingRepository bearingRepository,
            IBrandRepository brandRepository,
            IBearingTypeRepository bearingTypeRepository,
            ILogger<GetBearingByCodeQueryHandler> logger)
        {
            _bearingRepository = bearingRepository;
            _brandRepository = brandRepository;
            _bearingTypeRepository = bearingTypeRepository;
            _logger = logger;
        }

        /// <summary>
        /// 按型号查询轴承并映射为详情 DTO；型号不存在或已停用时返回 null（端点转 404）。
        /// </summary>
        public async Task<BearingDetailDto?> Handle(GetBearingByCodeQuery request, CancellationToken cancellationToken)
        {
            var bearing = await _bearingRepository.GetByPartNumberAsync(request.PartNumber, cancellationToken);
            if (bearing == null)
            {
                _logger.LogInformation("按型号查询未命中: {PartNumber}", request.PartNumber);
                return null;
            }

            // 改动说明（2026-11-30 修复按型号查询恒 404）：
            //   原实现用 bearing.ToDto() as BearingDetailDto 取详情，但 ToDto 只构造基类 BearingDto，
            //   基类实例无法转成派生类 BearingDetailDto，转换结果恒为 null，端点于是对所有型号都回 404。
            //   改为直接构造 BearingDetailDto，并按 ToDto 的字段口径映射公共字段后再补详情字段。
            var dto = new BearingDetailDto
            {
                Id = bearing.Id,
                PartNumber = bearing.PartNumber,
                OldNumber = bearing.OldNumber,
                Description = bearing.Description,
                BearingType = bearing.BearingType,
                BearingTypeId = bearing.BearingTypeId,
                BearingTypeName = bearing.BearingType,
                InnerDiameter = bearing.Dimensions.InnerDiameter,
                OuterDiameter = bearing.Dimensions.OuterDiameter,
                Width = bearing.Dimensions.Width,
                Weight = bearing.Weight,
                BrandId = bearing.BrandId,
                BrandName = bearing.Brand?.Name ?? string.Empty,
                BrandCountry = bearing.Brand?.Country,
                OriginCountry = bearing.OriginCountry,
                Category = bearing.Category.ToString(),
                IsStandard = bearing.IsStandard,
                ViewCount = bearing.ViewCount,
                FavoriteCount = bearing.FavoriteCount,
                Image3DUrl = bearing.Image3DUrl,
                Image2DUrl = bearing.Image2DUrl,
                DataSource = bearing.DataSource?.SourceType.ToString(),
                CreatedAt = bearing.CreatedAt,
                PrecisionGrade = bearing.PrecisionGrade,
                Material = bearing.Material,
                SealType = bearing.SealType,
                CageType = bearing.CageType,
                DynamicLoad = bearing.Performance?.DynamicLoad,
                StaticLoad = bearing.Performance?.StaticLoad,
                LimitingSpeed = bearing.Performance?.LimitingSpeed,
                LimitingSpeedGrease = bearing.Performance?.LimitingSpeedGrease,
                LimitingSpeedOil = bearing.Performance?.LimitingSpeedOil,
                StructureType = bearing.StructureType,
                SizeSeries = bearing.SizeSeries,
                ChamferRmin = bearing.ChamferRmin,
                ChamferRmax = bearing.ChamferRmax,
                Trademark = bearing.Trademark
            };

            // 改动说明（品牌与类型资料完善）：按型号所属品牌与类型补齐资料档案
            if (bearing.BrandId != Guid.Empty)
            {
                var brand = await _brandRepository.GetByIdAsync(bearing.BrandId, cancellationToken);
                dto.BrandProfile = brand?.ToDto();
            }
            if (bearing.BearingTypeId != Guid.Empty)
            {
                var bearingType = await _bearingTypeRepository.GetByIdAsync(bearing.BearingTypeId, cancellationToken);
                dto.TypeProfile = bearingType?.ToDto();
            }

            return dto;
        }
    }
}