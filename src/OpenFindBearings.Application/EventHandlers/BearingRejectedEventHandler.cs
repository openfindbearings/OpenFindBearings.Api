using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Events;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.EventHandlers
{
    /// <summary>
    /// 轴承审核拒绝事件处理器：把驳回结果与原因回传给商品所属商家的在职管理员。
    /// 改动说明（2026-12-09 全量测试 G5）：原实现用 SendToAdminsAsync 发给平台管理员，
    ///   正文还是商家 ID 与轴承 ID 的裸 GUID 拼接——通知对象错了（商家永远不知道自己被驳回的原因），
    ///   内容也无法阅读；现改为定位商家在职管理员，正文使用商家名称与轴承型号。
    /// </summary>
    public class BearingRejectedEventHandler : INotificationHandler<BearingRejectedEvent>
    {
        private readonly ILogger<BearingRejectedEventHandler> _logger;
        private readonly INotificationService _notificationService;
        private readonly IMerchantMemberRepository _members;
        private readonly IMerchantRepository _merchants;
        private readonly IBearingRepository _bearings;

        /// <summary>
        /// 构造处理器，注入通知服务与商家成员、商家、轴承三个只读仓储用于定位收件人并拼装可读正文
        /// </summary>
        public BearingRejectedEventHandler(
            ILogger<BearingRejectedEventHandler> logger,
            INotificationService notificationService,
            IMerchantMemberRepository members,
            IMerchantRepository merchants,
            IBearingRepository bearings)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
            _members = members ?? throw new ArgumentNullException(nameof(members));
            _merchants = merchants ?? throw new ArgumentNullException(nameof(merchants));
            _bearings = bearings ?? throw new ArgumentNullException(nameof(bearings));
        }

        /// <summary>
        /// 处理审核拒绝事件：查商家名称与轴承型号，向该商家全部在职管理员发送站内信
        /// </summary>
        public async Task Handle(BearingRejectedEvent notification, CancellationToken cancellationToken)
        {
            _logger.LogInformation(
                "轴承审核拒绝: 商家ID={MerchantId}, 轴承ID={BearingId}, 原因={RejectReason}",
                notification.MerchantId,
                notification.BearingId,
                notification.RejectReason);

            try
            {
                var merchant = await _merchants.GetByIdAsync(notification.MerchantId, cancellationToken);
                var bearing = await _bearings.GetByIdAsync(notification.BearingId, cancellationToken);

                var merchantName = string.IsNullOrWhiteSpace(merchant?.Name) ? "您的商家" : merchant!.Name;
                var partNumber = string.IsNullOrWhiteSpace(bearing?.PartNumber) ? "商品" : bearing!.PartNumber;

                var members = await _members.GetActiveByMerchantAsync(notification.MerchantId, cancellationToken);
                var adminIds = members.Where(m => m.IsAdmin).Select(m => m.UserId).Distinct().ToList();

                // 商家没有在职管理员时无法送达（例如管理员被移除），记录告警交由运营兜底，不静默失败
                if (adminIds.Count == 0)
                {
                    _logger.LogWarning("商家无在职管理员，商品驳回通知未送达: MerchantId={MerchantId}", notification.MerchantId);
                    return;
                }

                var body = $"您商家「{merchantName}」的轴承 {partNumber} 未通过审核。原因：{notification.RejectReason}。修改后可重新提交。";
                foreach (var userId in adminIds)
                {
                    await _notificationService.SendToUserAsync(userId, "商品审核未通过", body, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "通知商家审核拒绝失败: MerchantId={MerchantId}", notification.MerchantId);
            }
        }
    }
}