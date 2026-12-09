using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Application.Commands.Admin.RejectDocument
{
    /// <summary>
    /// 审核拒绝证照材料命令处理器。
    /// 改动说明（2026-12-09 全量测试 G4）：拒绝后补发商户站内信并带上拒绝原因——
    ///   后台弹窗承诺"结果将回传给商户"，原实现只落库，商家不知道被拒也不知道该改什么。
    /// </summary>
    public class RejectDocumentCommandHandler : IRequestHandler<RejectDocumentCommand>
    {
        private readonly IMerchantDocumentRepository _documentRepository;
        private readonly IMerchantMemberRepository _memberRepository;
        private readonly INotificationService _notificationService;
        private readonly ILogger<RejectDocumentCommandHandler> _logger;

        /// <summary>
        /// 构造处理器，注入材料仓储、商家成员仓储与站内信服务
        /// </summary>
        public RejectDocumentCommandHandler(
            IMerchantDocumentRepository documentRepository,
            IMerchantMemberRepository memberRepository,
            INotificationService notificationService,
            ILogger<RejectDocumentCommandHandler> logger)
        {
            _documentRepository = documentRepository;
            _memberRepository = memberRepository;
            _notificationService = notificationService;
            _logger = logger;
        }

        /// <summary>
        /// 审核拒绝：校验存在性后置为已拒绝并通知商户在职管理员（含拒绝原因）
        /// </summary>
        public async Task Handle(RejectDocumentCommand request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("审核拒绝营业执照: VerificationId={VerificationId}, ReviewedBy={ReviewedBy}, Reason={Reason}",
                request.VerificationId, request.ReviewedBy, request.Reason);

            var verification = await _documentRepository.GetByIdAsync(request.VerificationId, cancellationToken);
            if (verification == null)
                throw new InvalidOperationException($"审核记录不存在: {request.VerificationId}");

            verification.Reject(request.ReviewedBy, request.Reason);
            await _documentRepository.UpdateAsync(verification, cancellationToken);

            _logger.LogInformation("营业执照审核拒绝: VerificationId={VerificationId}", request.VerificationId);

            await NotifyMerchantAdminsAsync(
                verification.MerchantId,
                "证照材料审核未通过",
                $"您提交的证照材料未通过审核。原因：{request.Reason}。请按说明修正后重新提交。",
                cancellationToken);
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
                    _logger.LogWarning("商家无在职管理员，证照拒绝结果未送达: MerchantId={MerchantId}", merchantId);
                    return;
                }

                foreach (var userId in adminIds)
                {
                    await _notificationService.SendToUserAsync(userId, title, body, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "证照拒绝结果通知失败: MerchantId={MerchantId}", merchantId);
            }
        }
    }
}