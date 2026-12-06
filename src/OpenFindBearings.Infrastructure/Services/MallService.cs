using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Shared.Interfaces;
using OpenFindBearings.Application.Services;
// 改动说明（v2.10.0 寻货置顶）：需求置顶履约引用寻货聚合
using OpenFindBearings.Domain.Aggregates;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Domain.Services;

namespace OpenFindBearings.Infrastructure.Services
{
    /// <summary>
    /// 商城服务实现（v2.3.0 虚拟权益 + v2.4.0 商家挂礼托管）。
    /// 兑换顺序刻意固定为"全量校验 → 扣分 → 履约"：扣分内部即提交事务，
    /// 因此所有可预见失败（商品下架/库存/越权/非在售/防刷闸）都必须在扣分前拦掉；
    /// 履约阶段异常则原路退分并把订单标 Failed，绝不让用户白花积分。
    /// 实物礼品走托管模型：确认收货才结算进发布商户金库（受月顶），争议可退分
    /// </summary>
    public class MallService : IMallService
    {
        /// <summary>实物礼品自动确认收货天数（发货后起算，Admin 无配置入口，产品定死）</summary>
        public const int AutoConfirmDays = 7;

        private readonly IProductRepository _items;
        private readonly IProductOrderRepository _orders;
        // v3.0.0 履约域：服务权益购买后写持有记录
        private readonly IUserBenefitRepository _benefits;
        private readonly IMerchantBearingRepository _bearings;
        private readonly IMerchantMemberRepository _members;
        private readonly IMerchantRepository _merchants;
        // 改动说明（v2.10.0 寻货置顶）：需求置顶卡履约需要读写寻货聚合
        private readonly ISourcingDemandRepository _demands;
        private readonly IPointsService _points;
        private readonly IPointAccountRepository _accounts;
        // v2.5.0 商家经济：置顶折扣输入 + 结算后金牌重算
        private readonly IMerchantGradeService _merchantGrades;
        private readonly INotificationService _notifications;
        private readonly ISystemConfigRepository _configs;
        private readonly IUnitOfWork _unitOfWork;
        // 改动说明（v2.3.1）：履约失败路径需要 ChangeTracker.Clear 防脏批次外溢到退款
        private readonly OpenFindBearings.Infrastructure.Persistence.Data.ApplicationDbContext _context;
        private readonly ILogger<MallService> _logger;
        // v3.0.0 货架投影：置顶生效后即时同步排序权重
        private readonly OfferProjectionService _projection;
        // v3.3.0 收货地址簿：兑换时按 addressId 取地址快照

        public MallService(
            IProductRepository items,
            IProductOrderRepository orders,
            IUserBenefitRepository benefits,
            IMerchantBearingRepository bearings,
            IMerchantMemberRepository members,
            IMerchantRepository merchants,
            ISourcingDemandRepository demands,
            IPointsService points,
            IPointAccountRepository accounts,
            IMerchantGradeService grades,
            INotificationService notifications,
            ISystemConfigRepository configs,
            IUnitOfWork unitOfWork,
            OpenFindBearings.Infrastructure.Persistence.Data.ApplicationDbContext context,
            OfferProjectionService projection,
            ILogger<MallService> logger)
        {
            _items = items;
            _orders = orders;
            _benefits = benefits;
            _bearings = bearings;
            _members = members;
            _merchants = merchants;
            _demands = demands;
            _points = points;
            _accounts = accounts;
            _merchantGrades = grades;
            _notifications = notifications;
            _configs = configs;
            _unitOfWork = unitOfWork;
            _context = context;
            _projection = projection;
            _logger = logger;
        }

        /// <inheritdoc/>
        public async Task<MallCatalogResult> GetCatalogAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var items = await _items.GetSellableAsync(cancellationToken);
            var account = await _accounts.GetByUserIdAsync(userId, cancellationToken);

            var list = items.Select(i => new MallCatalogItem(
                i.Id, i.Key, i.Name, i.Description, i.Icon,
                1, i.PointsPrice,
                null,
                false, null,
                i.DurationHours, i.Stock, i.SoldCount, !i.HasStock(),
                i.TargetKind ?? 1)).ToList();

            return new MallCatalogResult(list, account?.Balance ?? 0);
        }

        /// <inheritdoc/>
        public async Task<RedeemResult> RedeemAsync(Guid userId, Guid itemId, Guid? targetRef, string? requestId,
            CancellationToken cancellationToken = default)
        {
            var item = await _items.GetByIdAsync(itemId, cancellationToken);
            if (item == null || !item.Enabled || !item.IsActive)
                return new RedeemResult(false, "商品不存在或已下架", null, 0, null);

            if (!item.HasStock())
                return new RedeemResult(false, "该权益已兑完", null, 0, null);

            var now = DateTime.UtcNow;
            var price = item.PointsPrice;

            // 当前仅置顶卡（服务 + 时长 + 目标类型）走即时履约；次数包等其他服务类暂未开放
            if (!item.DurationHours.HasValue || !item.TargetKind.HasValue)
                return new RedeemResult(false, "该权益即将上线，敬请期待", null, 0, null);

            var isDemandPin = item.TargetKind == Product.TargetKindDemand;
            MerchantBearing? bearing = null;
            SourcingDemand? demand = null;
            MerchantMember? member = null;

            if (!targetRef.HasValue)
                return new RedeemResult(false, isDemandPin ? "请选择要置顶的寻货需求" : "请选择要置顶的商品", null, 0, null);

            if (isDemandPin)
            {
                demand = await _demands.GetByIdAsync(targetRef.Value, cancellationToken);
                if (demand == null)
                    return new RedeemResult(false, "寻货需求不存在", null, 0, null);
                if (demand.PublisherUserId != userId)
                    return new RedeemResult(false, "只能置顶自己发布的寻货需求", null, 0, null);
                if (!demand.IsOpen)
                    return new RedeemResult(false, "仅进行中的需求可置顶", null, 0, null);
            }
            else
            {
                // 商品置顶按购买者最佳商家等级打折（Lv3 九折/Lv4 八折），折扣是商家福利
                var buyerMerchant = await _merchantGrades.GetBestForUserAsync(userId, cancellationToken);
                price = MerchantBuffs.ApplyPinDiscount(price, buyerMerchant?.Grade ?? 0);
                bearing = await _bearings.GetByIdAsync(targetRef.Value, cancellationToken);
                if (bearing == null)
                    return new RedeemResult(false, "商品不存在", null, 0, null);
                member = await _members.GetActiveByUserAndMerchantAsync(userId, bearing.MerchantId, cancellationToken);
                if (member == null)
                    return new RedeemResult(false, "只能置顶自己商户的商品", null, 0, null);
                if (bearing.SaleState != SaleState.OnSale)
                    return new RedeemResult(false, "仅在售商品可置顶", null, 0, null);
            }

            if (price <= 0)
                return new RedeemResult(false, "商品价格配置异常，请联系平台", null, 0, null);

            var bizId = string.IsNullOrWhiteSpace(requestId) ? null : $"mall:{requestId}";
            if (bizId == null)
                return new RedeemResult(false, "缺少幂等键，请重试", null, 0, null);

            // 统一走个人积分支付
            int deducted;
            try
            {
                deducted = await _points.DeductAsync(userId, PointTransaction.TypeMallRedeem, price, bizId,
                    $"兑换：{item.Name}", cancellationToken);
            }
            catch (InvalidOperationException)
            {
                return new RedeemResult(false, "积分不足，去任务中心赚积分吧", null, 0, null);
            }
            if (deducted == 0)
                return new RedeemResult(false, "请勿重复提交", null, 0, null);

            // 履约：建单 + 权益生效 + 扣库存，一次提交（金库支出与订单同批，天然原子）
            var order = ProductOrder.Create(userId, item, price, targetRef);
            try
            {
                await _orders.AddAsync(order, cancellationToken);

                // 改动说明（v2.10.0）：按 TargetKind 履约到商品或需求，置顶时长按卡配置
                DateTime? pinnedUntil;
                if (isDemandPin)
                {
                    demand!.Pin(item.DurationHours ?? 24, now);
                    await _demands.UpdateAsync(demand, cancellationToken);
                    pinnedUntil = demand.PinnedUntil;
                }
                else
                {
                    bearing!.Pin(now, item.DurationHours ?? 24);
                    await _bearings.UpdateAsync(bearing, cancellationToken);
                    pinnedUntil = bearing.PinnedUntil;
                }
                order.MarkFulfilled($"置顶至 {pinnedUntil:yyyy-MM-dd HH:mm} (UTC)");

                item.ConsumeStock();
                await _items.UpdateAsync(item, cancellationToken);

                // v3.0.0 履约域：记录权益持有（时长型，起止与置顶一致），与订单同事务提交
                if (pinnedUntil.HasValue)
                {
                    var benefit = UserBenefit.Create(userId, item, order.Id, targetRef, now, pinnedUntil, null);
                    await _benefits.AddAsync(benefit, cancellationToken);
                }

                await _unitOfWork.SaveChangesAsync(cancellationToken);

                // v3.0.0 货架投影：商品置顶后即时更新排序权重（投影失败不阻断兑换，每日重建兜底）
                if (!isDemandPin && bearing != null)
                {
                    try { await _projection.SyncBearingAsync(bearing.Id, cancellationToken); }
                    catch (Exception pex) { _logger.LogWarning(pex, "置顶后货架投影同步失败，等待每日重建兜底"); }
                }

                _logger.LogInformation("商城兑换成功: UserId={UserId}, Item={Key}, Points={Points}, Order={OrderId}",
                    userId, item.Key, price, order.Id);

                return new RedeemResult(true, null, order.Id, price, pinnedUntil);
            }
            catch (Exception ex)
            {
                // 改动说明（v2.3.1 登录修复同款污染链）：本批失败后 order/bearing/item 仍挂 tracker，
                // 直接退分会让 GrantCore 的 SaveChanges 连带重试这些脏行、二次失败导致积分蒸发。
                // 先 Clear 本请求跟踪（此后除退分外无其他待写），再把订单以 Failed 回挂、与退款流水同批提交
                _logger.LogError(ex, "商城履约失败，执行退分: UserId={UserId}, Item={Key}", userId, item.Key);
                _context.ChangeTracker.Clear();
                order.MarkFailed(ex.Message);
                await _orders.AddAsync(order, cancellationToken);
                await _points.RefundAsync(userId, price, $"mall_refund:{order.Id:N}",
                    $"兑换失败退款：{item.Name}", cancellationToken: cancellationToken);
                return new RedeemResult(false, "兑换失败，积分已退回", null, price, null);
            }
        }

        /// <inheritdoc/>
        public async Task<(List<MallOrderItem> Items, int Total)> GetMyOrdersAsync(Guid userId, int page, int pageSize,
            CancellationToken cancellationToken = default)
        {
            var (orders, total) = await _orders.GetByUserPagedAsync(userId, page, pageSize, cancellationToken);
            var items = orders.Select(o => new MallOrderItem(
                o.Id, o.ProductKey, o.ProductName, o.PointsSpent, (int)o.Status, o.Remark, o.CreatedAt, o.FulfilledAt)).ToList();
            return (items, total);
        }

        /// <summary>手机号脱敏展示（138****0000），商家侧看全量走订单详情接口按需</summary>
        private static string? MaskPhone(string? phone) =>
            phone is { Length: >= 7 } ? phone[..3] + "****" + phone[^4..] : phone;

        /// <summary>通知商户全体在职管理员（站内信）；单商户管理员数量有限，逐个 await 安全</summary>
        private async Task NotifyMerchantAdminsAsync(Guid merchantId, string title, string body, Guid bizId,
            CancellationToken cancellationToken)
        {
            var admins = await _members.GetActiveByMerchantAsync(merchantId, cancellationToken);
            foreach (var admin in admins.Where(m => m.IsAdmin))
            {
                await _notifications.AddInAppAsync(admin.UserId, Notification.TypeGiftOrder, title, body, Notification.BizMallOrder, bizId, cancellationToken);
            }
        }

        /// <summary>业务月首（UTC）：委托 BusinessClock.BusinessMonthStartUtc（v2.13.2 收敛）</summary>
        private static DateTime BusinessMonthStartUtc() => BusinessClock.BusinessMonthStartUtc;

        /// <summary>读 Business.* 整型配置（缺失/非法回退默认）</summary>
        private async Task<int> GetConfigAsync(string key, int fallback, CancellationToken ct)
        {
            var parsed = await _configs.GetValueAsync<int?>(key, null);
            return parsed.HasValue && parsed.Value >= 0 ? parsed.Value : fallback;
        }
    }
}
