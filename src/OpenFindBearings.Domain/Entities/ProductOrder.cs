using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Enums;

namespace OpenFindBearings.Domain.Entities
{
    /// <summary>
    /// 商品订单（v3.0.0 商品域重构）：一次积分兑换的完整凭据，替代原 MallOrder。
    /// 商品名与单价做快照——目录后续改价不影响历史订单展示与对账。
    /// 服务类权益自动履约，正常路径在同一事务内 Pending 转 Fulfilled。
    /// </summary>
    public class ProductOrder : BaseEntity
    {
        /// <summary>兑换用户 ID</summary>
        public Guid UserId { get; private set; }

        /// <summary>订单号（v3.2.0，唯一，形如 EX202612061405123456）</summary>
        public string OrderNo { get; private set; } = string.Empty;

        /// <summary>订单类型（v3.2.0）：1=积分兑换 / 2=交易（闭源预留）</summary>
        public OrderType OrderType { get; private set; } = OrderType.Exchange;

        /// <summary>商品 ID（目录行；快照字段另存，删目录不丢历史）</summary>
        public Guid ProductId { get; private set; }

        /// <summary>商品键快照</summary>
        public string ProductKey { get; private set; } = string.Empty;

        /// <summary>商品名快照</summary>
        public string ProductName { get; private set; } = string.Empty;

        /// <summary>实付积分快照</summary>
        public int PointsSpent { get; private set; }

        /// <summary>实付现金快照（开源恒空，闭源交易版启用）</summary>
        public decimal? CashPaid { get; private set; }

        /// <summary>订单状态</summary>
        public ProductOrderStatus Status { get; private set; } = ProductOrderStatus.Pending;

        /// <summary>履约目标引用（置顶卡=MerchantBearingId；其他类别可空）</summary>
        public Guid? TargetRef { get; private set; }

        /// <summary>履约备注/失败原因</summary>
        public string? Remark { get; private set; }

        /// <summary>履约时间（UTC）</summary>
        public DateTime? FulfilledAt { get; private set; }

        /// <summary>发货状态：虚拟权益 NotApplicable，实物商品走 ToShip 到 Shipped 到 Received/Refunded</summary>
        public ProductOrderShipStatus ShipStatus { get; private set; }

        /// <summary>收货人姓名（实物兑换必填）</summary>
        public string? ReceiverName { get; private set; }

        /// <summary>收货人电话（实物兑换必填；同址同机月限单的反作弊维度）</summary>
        public string? ReceiverPhone { get; private set; }

        /// <summary>收货地址（实物兑换必填）</summary>
        public string? ReceiverAddress { get; private set; }

        /// <summary>物流单号（商家发货必填）</summary>
        public string? ShipTracking { get; private set; }

        /// <summary>发货时间（UTC；N 天自动确认收货的起算点）</summary>
        public DateTime? ShippedAt { get; private set; }

        /// <summary>确认收货时间（UTC）</summary>
        public DateTime? ReceivedAt { get; private set; }

        /// <summary>EF 无参构造</summary>
        protected ProductOrder() { }

        /// <summary>生成订单号（v3.2.0）：EX + UTC 时间戳 + 6 位 Guid 片段，唯一索引兜底</summary>
        private static string NewOrderNo()
            => $"EX{DateTime.UtcNow:yyyyMMddHHmmss}{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        /// <summary>
        /// 创建订单（扣分成功后同事务写入；bizId 幂等由积分流水侧保证）。
        /// 实物商品传入收货三件套，物流走 ShipStatus。
        /// </summary>
        public static ProductOrder Create(Guid userId, Product product, int pointsSpent, Guid? targetRef,
            string? receiverName = null, string? receiverPhone = null, string? receiverAddress = null)
        {
            var isPhysical = product.Kind == ProductKind.Physical;
            return new ProductOrder
            {
                UserId = userId,
                OrderNo = NewOrderNo(),
                OrderType = OrderType.Exchange,
                ProductId = product.Id,
                ProductKey = product.Key,
                ProductName = product.Name,
                PointsSpent = pointsSpent,
                TargetRef = targetRef,
                Status = ProductOrderStatus.Pending,
                ShipStatus = isPhysical ? ProductOrderShipStatus.ToShip : ProductOrderShipStatus.NotApplicable,
                ReceiverName = receiverName,
                ReceiverPhone = receiverPhone,
                ReceiverAddress = receiverAddress,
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

        /// <summary>商家发货（仅待发货态可转）：记录物流单号，起算 N 天自动确认</summary>
        public void MarkShipped(string tracking)
        {
            if (ShipStatus != ProductOrderShipStatus.ToShip)
                throw new InvalidOperationException("订单当前不可发货");
            ShipStatus = ProductOrderShipStatus.Shipped;
            ShipTracking = tracking;
            ShippedAt = DateTime.UtcNow;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>确认收货（手动或自动）：结算前置状态</summary>
        public void MarkReceived(bool auto)
        {
            if (ShipStatus != ProductOrderShipStatus.Shipped)
                throw new InvalidOperationException("订单当前不可确认收货");
            ShipStatus = ProductOrderShipStatus.Received;
            ReceivedAt = DateTime.UtcNow;
            if (auto) Remark = "发货满期自动确认收货";
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>标记履约失败（调用方须同事务退分）</summary>
        public void MarkFailed(string reason)
        {
            Status = ProductOrderStatus.Failed;
            Remark = reason;
            UpdatedAt = DateTime.UtcNow;
        }

        /// <summary>退款（原路退分后标记；实物单同步终止物流态）</summary>
        public void MarkRefunded(string reason)
        {
            Status = ProductOrderStatus.Refunded;
            Remark = reason;
            if (ShipStatus is ProductOrderShipStatus.ToShip or ProductOrderShipStatus.Shipped)
                ShipStatus = ProductOrderShipStatus.Refunded;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}