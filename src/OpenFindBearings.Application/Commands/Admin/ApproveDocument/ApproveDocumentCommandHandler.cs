using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Admin.ApproveDocument
{
    /// <summary>
    /// 审核通过证照材料命令处理器（v2.7.0：仅处理入驻后的材料变更队列）。
    /// 改动说明：移除旧"执照通过即自动认证商家"耦合——认证改由 verify 端点按材料矩阵口径独立判定
    /// 改动说明（2026-12-09 全量测试 G4）：审核通过后补发商户站内信。后台弹窗明确承诺"结果将回传给商户"，
    ///   而原实现只落库、商家侧完全无感知，与商品/寻货审核的闭环口径不一致。
    /// </summary>
    public class ApproveDocumentCommandHandler : IRequestHandler<ApproveDocumentCommand>
    {
        private readonly IMerchantDocumentRepository _documentRepository;
        private readonly IMerchantMemberRepository _memberRepository;
        private readonly INotificationService _notificationService;
        private readonly ILogger<ApproveDocumentCommandHandler> _logger;

        /// <summary>
        /// 构造处理器，注入材料仓储、商家成员仓储（定位收件人）与站内信服务
        /// </summary>
        public ApproveDocumentCommandHandler(
            IMerchantDocumentRepository documentRepository,
            IMerchantMemberRepository memberRepository,
            INotificationService notificationService,
            ILogger<ApproveDocumentCommandHandler> logger)
        {
            _documentRepository = documentRepository;
            _memberRepository = memberRepository;
            _notificationService = notificationService;
            _logger = logger;
        }

        /// <summary>
        /// 审核通过：校验状态后置为已通过并通知商户在职管理员
        /// </summary>
        public async Task Handle(ApproveDocumentCommand request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("审核通过证照材料: DocumentId={DocumentId}, ReviewedBy={ReviewedBy}",
                request.VerificationId, request.ReviewedBy);

            var document = await _documentRepository.GetByIdAsync(request.VerificationId, cancellationToken);
            if (document == null)
                throw new InvalidOperationException($"审核记录不存在: {request.VerificationId}");

            if (document.Status != DocumentStatus.Pending)
                throw new InvalidOperationException($"该材料已审核: {request.VerificationId}");

            document.Approve(request.ReviewedBy, request.Comment);
            await _documentRepository.UpdateAsync(document, cancellationToken);

            _logger.LogInformation("证照材料审核通过: DocumentId={DocumentId}, MerchantId={MerchantId}",
                document.Id, document.MerchantId);

            var body = string.IsNullOrWhiteSpace(request.Comment)
                ? "您提交的证照材料已通过平台审核。"
                : $"您提交的证照材料已通过平台审核。说明：{request.Comment.Trim()}";
            await NotifyMerchantAdminsAsync(document.MerchantId, "证照材料审核通过", body, cancellationToken);
        }

        /// <summary>
        /// 向该商家的全部在职管理员发送站内信；没有在职管理员时记录告警，不阻断主流程
        /// </summary>
        private async Task NotifyMerchantAdminsAsync(Guid merchantId, string title, string body, CancellationToken cancellationToken)
        {
            try
            {
                var members = await _memberRepository.GetActiveByMerchantAsync(merchantId, cancellationToken);
                var adminIds = members.Where(m => m.IsAdmin).Select(m => m.UserId).Distinct().ToList();
                if (adminIds.Count == 0)
                {
                    _logger.LogWarning("商家无在职管理员，证照审核结果未送达: MerchantId={MerchantId}", merchantId);
                    return;
                }

                foreach (var userId in adminIds)
                {
                    await _notificationService.SendToUserAsync(userId, title, body, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "证照审核结果通知失败: MerchantId={MerchantId}", merchantId);
            }
        }
    }
}