using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 服务权益兑换订单：一次积分兑换的完整凭据。
    /// 商品名与单价做快照——目录后续改价不影响历史订单展示与对账。
    /// 服务类权益自动履约，正常路径在同一事务内 Pending 转 Fulfilled。
    /// 实物商品交易由独立交易服务承接，本表不保存收货与物流信息。
    /// </summary>
    public class ProductOrder : BaseEntity
    {
        /// <summary>兑换用户 ID</summary>
        public Guid UserId { get; private set; }

        /// <summary>订单号（唯一，形如 EX202612061405123456）</summary>
        public string OrderNo { get; private set; } = string.Empty;

        /// <summary>商品 ID（目录行；快照字段另存，删目录不丢历史）</summary>
        public Guid ProductId { get; private set; }

        /// <summary>商品键快照</summary>
        public string ProductKey { get; private set; } = string.Empty;

        /// <summary>商品名快照</summary>
        public string ProductName { get; private set; } = string.Empty;

        /// <summary>实付积分快照</summary>
        public int PointsSpent { get; private set; }

        /// <summary>订单状态</summary>
        public ProductOrderStatus Status { get; private set; } = ProductOrderStatus.Pending;

        /// <summary>履约目标引用（置顶卡=MerchantBearingId 或 SourcingDemandId）</summary>
        public Guid? TargetRef { get; private set; }

        /// <summary>履约备注/失败原因</summary>
        public string? Remark { get; private set; }

        /// <summary>履约时间（UTC）</summary>
        public DateTime? FulfilledAt { get; private set; }

        /// <summary>EF 无参构造</summary>
        protected ProductOrder() { }

        /// <summary>生成订单号：EX + UTC 时间戳 + 6 位 Guid 片段，唯一索引兜底</summary>
        private static string NewOrderNo()
            => $"EX{DateTime.UtcNow:yyyyMMddHHmmss}{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        /// <summary>创建订单（扣分成功后同事务写入；bizId 幂等由积分流水侧保证）</summary>
        public static ProductOrder Create(Guid userId, Product product, int pointsSpent, Guid? targetRef)
        {
            return new ProductOrder
            {
                UserId = userId,
                OrderNo = NewOrderNo(),
                ProductId = product.Id,
                ProductKey = product.Key,
                ProductName = product.Name,
                PointsSpent = pointsSpent,
                TargetRef = targetRef,
                Status = ProductOrderStatus.Pending,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
        }

        /// <summary>标记履约成功（权益已生效）</summary>
        public void MarkFulfilled(string? remark = null)
        {
            Status = ProductOrderStatus.Fulfilled;
            Remark = remark;
            FulfilledAt = DateTime.UtcNow;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>标记履约失败（调用方须同事务退分）</summary>
        public void MarkFailed(string reason)
        {
            Status = ProductOrderStatus.Failed;
            Remark = reason;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>退款（原路退分后标记）</summary>
        public void MarkRefunded(string reason)
        {
            Status = ProductOrderStatus.Refunded;
            Remark = reason;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}