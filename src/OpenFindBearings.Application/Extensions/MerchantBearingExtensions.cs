using OpenFindBearings.Application.DTOs;
using OpenFindBearings.Domain.Entities;

namespace OpenFindBearings.Application.Extensions
{
    public static class MerchantBearingExtensions
    {
        /// <summary>
        /// 商家-轴承关联 → 公共 DTO（v1.6.0 数据可信联动重构）。
        /// 改动说明：合并原 ToPublicDto/ToAuthenticatedDto 两个同输出方法（isAuthenticated 参数
        ///   最终仅用于屏蔽联系方式，现已由"电话单轨"整体移除联系方式，故参数与方法一并删除）；
        ///   新增 BearingDataSource 下发，供前端对参数标注"仅供参考"。
        /// </summary>
        /// <param name="isAuthenticated">
        /// 查看者是否已登录（2026-11-29 修复）：此前硬编码 IsPriceVisible(true)，商家设置的
        /// 「仅登录可见」价格对匿名用户同样下发；现按真实登录态计算，不可见时价格文本与数值置空。
        /// </param>
        public static MerchantBearingDto ToDto(this MerchantBearing mb, bool isAuthenticated = false)
        {
            var priceVisible = mb.IsPriceVisible(isAuthenticated);
            return new MerchantBearingDto
            {
                Id = mb.Id,
                MerchantId = mb.MerchantId,
                MerchantName = mb.Merchant?.Name,
                MerchantGrade = mb.Merchant?.Grade.ToString(),
                MerchantCity = mb.Merchant?.Contact?.City,
                IsPriceVisible = priceVisible,

                // 轴承参数来源（可信标注数据源）：Internet/OcrExtract/SeedData=仅供参考
                BearingDataSource = mb.Bearing?.DataSource?.SourceType.ToString(),

                // ========== 其他字段 ==========
                MerchantIsVerified = mb.Merchant?.IsVerified ?? false,
                BearingId = mb.BearingId,
                BearingPartNumber = mb.Bearing?.PartNumber ?? string.Empty,
                BearingOldNumber = mb.Bearing?.OldNumber,
                BearingTypeName = mb.Bearing?.BearingType,
                BrandName = mb.Bearing?.Brand?.Name,
                BrandLevel = mb.Bearing?.Brand?.Level.ToString(),
                Dimensions = mb.Bearing != null
                        ? $"{mb.Bearing.Dimensions.InnerDiameter}×{mb.Bearing.Dimensions.OuterDiameter}×{mb.Bearing.Dimensions.Width}"
                        : null,
                // 改动说明（v2.14.0 商城导购）：商品卡需主图，从关联轴承带出（匿名也可见，图为公开信息）
                Image3DUrl = mb.Bearing?.Image3DUrl,
                Image2DUrl = mb.Bearing?.Image2DUrl,
                // v2.22.0 商家实拍图：商城/商品卡优先展示商家自己的图，无图回退型号主图
                MerchantImageUrls = mb.ImageUrls.ToList(),
                CoverImageUrl = mb.CoverImageUrl
                    ?? mb.Bearing?.Image3DUrl
                    ?? mb.Bearing?.Image2DUrl,
                // 价格按可见性下发：商家选「仅登录可见」时匿名用户拿不到文本与数值
                PriceVisibility = mb.PriceVisibility,
                PriceDescription = priceVisible ? mb.PriceDescription : null,
                NumericPrice = priceVisible ? mb.NumericPrice : null,
                StockDescription = mb.StockDescription,
                MinOrderDescription = mb.MinOrderDescription,
                Remarks = mb.Remarks,
                // v2.15.0 状态统一：SaleState + ReviewStatus
                SaleState = mb.SaleState,
                RestockEta = mb.RestockEta,
                ReviewStatus = mb.ReviewStatus,
                ApprovalComment = mb.ApprovalComment,
                ViewCount = mb.ViewCount,
                CreatedAt = mb.CreatedAt,
                UpdatedAt = mb.UpdatedAt
            };
        }
    }
}