using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 权益持有记录（v3.0.0 履约域）：服务类商品购买后的生效凭据。
    /// 置顶生效的唯一事实仍由 MerchantBearing.PinnedUntil 表达，本表只做购买记录与审计，
    /// 避免两处状态不一致；次数包以 RemainingCount 作为余额。
    /// </summary>
    public class UserBenefit : BaseEntity
    {
        /// <summary>持有用户 ID</summary>
        public Guid UserId { get; private set; }

        /// <summary>来源商品 ID</summary>
        public Guid ProductId { get; private set; }

        /// <summary>来源订单 ID</summary>
        public Guid ProductOrderId { get; private set; }

        /// <summary>权益类型（与商品 Key 对应，如 pin_24h、sourcing_pack）</summary>
        public string BenefitType { get; private set; } = string.Empty;

        /// <summary>作用对象引用（置顶=MerchantBearingId，可按需为空）</summary>
        public Guid? TargetRef { get; private set; }

        /// <summary>生效开始（UTC）</summary>
        public DateTime? StartAt { get; private set; }

        /// <summary>生效结束（UTC，时长型权益）</summary>
        public DateTime? EndAt { get; private set; }

        /// <summary>剩余次数（次数型权益；时长型为 null）</summary>
        public int? RemainingCount { get; private set; }

        /// <summary>持有状态（v3.1.0）：即时兑换后为 Active；预备未使用时为 Unused，激活后转 Active</summary>
        public UserBenefitStatus Status { get; private set; } = UserBenefitStatus.Active;

        /// <summary>EF 无参构造</summary>
        protected UserBenefit() { }

        /// <summary>
        /// 创建权益持有记录。时长型传 endAt，次数型传 remainingCount，两者可独立使用。
        /// </summary>
        public static UserBenefit Create(Guid userId, Product product, Guid orderId,
            Guid? targetRef, DateTime? startAt, DateTime? endAt, int? remainingCount)
        {
            return new UserBenefit
            {
                UserId = userId,
                ProductId = product.Id,
                ProductOrderId = orderId,
                BenefitType = product.Key,
                TargetRef = targetRef,
                StartAt = startAt,
                EndAt = endAt,
                RemainingCount = remainingCount,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
        }

        /// <summary>消耗一次次数（次数型权益）；余额不足抛异常防止超扣</summary>
        public void ConsumeOnce()
        {
            if (!RemainingCount.HasValue || RemainingCount.Value <= 0)
                throw new InvalidOperationException("权益次数不足");
            RemainingCount--;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}