using OpenFindBearings.Domain.Abstractions;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 买家收货地址（v3.3.0）：兑换实物礼品时从中选择，订单保存地址快照。
    /// 省市区允许部分为空，详细地址必填；每用户最多 20 条、默认地址最多一条。
    /// </summary>
    public class UserAddress : BaseEntity
    {
        /// <summary>归属买家 ID</summary>
        public Guid UserId { get; private set; }

        /// <summary>收货人姓名</summary>
        public string ReceiverName { get; private set; } = string.Empty;

        /// <summary>手机号（含区号亦可）</summary>
        public string Phone { get; private set; } = string.Empty;

        /// <summary>省（可空）</summary>
        public string? Province { get; private set; }

        /// <summary>市（可空）</summary>
        public string? City { get; private set; }

        /// <summary>区/县（可空）</summary>
        public string? District { get; private set; }

        /// <summary>详细地址（街道门牌）</summary>
        public string Detail { get; private set; } = string.Empty;

        /// <summary>是否默认地址（每用户最多一条）</summary>
        public bool IsDefault { get; private set; }

        /// <summary>EF 无参构造</summary>
        protected UserAddress() { }

        /// <summary>创建收货地址</summary>
        public static UserAddress Create(Guid userId, string receiverName, string phone,
            string? province, string? city, string? district, string detail, bool isDefault)
        {
            return new UserAddress
            {
                UserId = userId,
                ReceiverName = receiverName.Trim(),
                Phone = phone.Trim(),
                Province = string.IsNullOrWhiteSpace(province) ? null : province.Trim(),
                City = string.IsNullOrWhiteSpace(city) ? null : city.Trim(),
                District = string.IsNullOrWhiteSpace(district) ? null : district.Trim(),
                Detail = detail.Trim(),
                IsDefault = isDefault,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
        }

        /// <summary>编辑收货信息（默认标记单独由 SetDefault 控制）</summary>
        public void Update(string receiverName, string phone,
            string? province, string? city, string? district, string detail)
        {
            ReceiverName = receiverName.Trim();
            Phone = phone.Trim();
            Province = string.IsNullOrWhiteSpace(province) ? null : province.Trim();
            City = string.IsNullOrWhiteSpace(city) ? null : city.Trim();
            District = string.IsNullOrWhiteSpace(district) ? null : district.Trim();
            Detail = detail.Trim();
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>设置/取消默认标记（唯一性由应用层事务保证）</summary>
        public void SetDefault(bool value)
        {
            IsDefault = value;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>完整地址文本（省市区拼接 + 详细地址），订单快照使用</summary>
        public string FullAddress =>
            $"{Province}{City}{District}{Detail}";
    }
}