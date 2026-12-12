using MediatR;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Commands.Merchants.ApplicationCleanup;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Application.Exceptions;
using OpenFindBearings.Domain.Aggregates;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Repositories;
using OpenFindBearings.Domain.ValueObjects;

namespace OpenFindBearings.Application.Commands.Merchants.ApplyMerchant
{
    /// <summary>
    /// 商户入驻申请命令处理器
    /// self：新建 Pending 商户 + 申请人 MerchantAdmin 成员；claim：认领互联网商家并绑定管理员
    /// </summary>
    public class ApplyMerchantCommandHandler : IRequestHandler<ApplyMerchantCommand, Guid>
    {
        private readonly IMerchantRepository _merchantRepository;
        private readonly IMerchantMemberRepository _merchantMemberRepository;
        private readonly IMerchantDocumentRepository _documentRepository;
        // 改动说明（v2.16.0）：接管重置需清商品关联与待确认邀请，注入两仓储
        private readonly IMerchantBearingRepository _merchantBearingRepository;
        private readonly IStaffInvitationRepository _invitationRepository;
        private readonly INotificationService _notificationService;
        // 改动说明（2026-12-12 主业务门控）：入驻属主业务，要求申请人账号已绑定手机号
        private readonly IUserRepository _userRepository;
        private readonly ILogger<ApplyMerchantCommandHandler> _logger;

        public ApplyMerchantCommandHandler(
            IMerchantRepository merchantRepository,
            IMerchantMemberRepository merchantMemberRepository,
            IMerchantDocumentRepository documentRepository,
            IMerchantBearingRepository merchantBearingRepository,
            IStaffInvitationRepository invitationRepository,
            INotificationService notificationService,
            IUserRepository userRepository,
            ILogger<ApplyMerchantCommandHandler> logger)
        {
            _merchantRepository = merchantRepository;
            _merchantMemberRepository = merchantMemberRepository;
            _documentRepository = documentRepository;
            _merchantBearingRepository = merchantBearingRepository;
            _invitationRepository = invitationRepository;
            _notificationService = notificationService;
            _userRepository = userRepository;
            _logger = logger;
        }

        public async Task<Guid> Handle(ApplyMerchantCommand request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("商户入驻申请: Mode={Mode}, Applicant={ApplicantUserId}",
                request.Mode, request.ApplicantUserId);

            if (request.ApplicantUserId == Guid.Empty)
            {
                throw new InvalidOperationException("请先登录后再申请入驻");
            }

            // 改动说明（2026-12-12 主业务门控）：入驻需要人工审核、后续签约对账，
            //   账号必须真实可联系；未绑定手机号的账号（如微信静默建的空号）先引导绑定
            var applicantUser = await _userRepository.GetByIdAsync(request.ApplicantUserId, cancellationToken);
            if (applicantUser != null && string.IsNullOrWhiteSpace(applicantUser.Mobile))
            {
                throw new PhoneRequiredException("申请入驻需要先绑定手机号");
            }

            // 改动说明：企业名称（营业执照全称）升级为必填（self/claim 统一入口校验）——
            //   审核依据需要主体公司名，此前选填导致审批列表大量空值盲审；前端表单已同步加校验
            if (string.IsNullOrWhiteSpace(request.CompanyName))
            {
                throw new InvalidOperationException("企业名称（营业执照全称）不能为空");
            }

            // 改动说明（v2.11.0）：统一社会信用代码升必填——审核需比对执照代码，
            //   且 Active 后该字段锁定（仅空值可补录一次），入驻时不填等于永久缺失
            var creditCodeError = Application.DTOs.DocumentRequirements.ValidateCreditCode(request.UnifiedSocialCreditCode);
            if (creditCodeError != null)
            {
                throw new InvalidOperationException(creditCodeError);
            }

            // 改动说明（v2.7.0）：商家类型升必填——材料必备性矩阵按类型判定（授权经销商要授权书），
            //   此前 self 缺省 Trader 会让授权商钻"贸易商只需执照"的空子
            if (!request.Type.HasValue || !Enum.IsDefined(typeof(MerchantType), request.Type.Value))
            {
                throw new InvalidOperationException("请选择商家类型");
            }

            // 改动说明（v2.7.0）：入驻材料分层——按矩阵校验随单材料（全类型必含营业执照、
            //   授权经销商另需品牌授权书），不再允许"空单先入驻后补照"
            var documentError = Application.DTOs.DocumentRequirements.Validate(
                (MerchantType)request.Type.Value, request.Documents);
            if (documentError != null)
            {
                throw new InvalidOperationException(documentError);
            }

            var merchant = request.Mode == "claim"
                ? await ApplyClaimAsync(request, cancellationToken)
                : await ApplySelfAsync(request, cancellationToken);

            // 改动说明（v2.7.0）：随单材料逐条落待审记录（原单一执照 FileUrl 泛化为多类型集合），
            //   审核通过/拒绝时由 Approve/Reject 处理器级联置状态
            foreach (var doc in request.Documents!)
            {
                await _documentRepository.AddAsync(
                    new MerchantDocument(merchant.Id, doc.Type, doc.FileUrl.Trim(), request.ApplicantUserId),
                    cancellationToken);
            }

            // 新入驻申请通知管理员（运营及时进入审核队列；发送失败不影响申请本身）
            await _notificationService.SendToAdminsAsync(
                "新商户入驻申请",
                $"商户「{merchant.Name}」提交了入驻申请，请到入驻审批处理。",
                cancellationToken);

            return merchant.Id;
        }

        /// <summary>
        /// 模式 self：新建商家（待审核）+ 申请人管理员成员
        /// </summary>
        private async Task<Merchant> ApplySelfAsync(ApplyMerchantCommand request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new InvalidOperationException("商家名称不能为空");
            }

            // 改动说明：真人新建前查重，避免与库中已有商户产生重名/同信用代码的重复记录。
            //   命中可认领商户（未认证+无在职成员）→ 抛冲突异常引导前端改为认领；
            //   命中已认证/已被认领商户 → 直接拒绝；无命中才新建。
            await EnsureNoSelfDuplicateAsync(request, cancellationToken);

            // 改动说明（2026-11-30）：改命名参数——ContactInfo 构造第 4 位是 qq，
            // 原先按位置传 5 个会把「邮箱」塞进 qq、「地址」塞进 email，导致商户邮箱列存地址、地址丢失
            var contact = new ContactInfo(
                contactPerson: request.ContactPerson,
                phone: request.Phone,
                mobile: request.Mobile,
                qq: null,
                email: request.Email,
                address: request.Address);

            var merchant = new Merchant(
                request.Name.Trim(),
                (MerchantType)request.Type!.Value,
                contact);

            merchant.UpdateBasicInfo(
                companyName: request.CompanyName,
                unifiedSocialCreditCode: request.UnifiedSocialCreditCode,
                description: request.Description,
                businessScope: null,
                logoUrl: null,
                website: null);

            // 改动说明：真人新建的商户即"人工维护"，来源置 Manual，杜绝被后续互联网同步覆盖或夺走；
            //   此前 ApplySelf 未设来源(null)，会被 BatchCreateMerchants 视为可覆盖并回填 Internet（漏洞修复）
            merchant.SetDataSource(DataSource.FromManual("apply-self"));
            // 改动说明：标记入驻渠道为 Self，申请人撤回时据此硬删除商户（见 WithdrawApplicationCommandHandler）
            merchant.MarkApplicationMode(ApplicationMode.Self);

            await _merchantRepository.AddAsync(merchant, cancellationToken);

            var member = new MerchantMember(
                request.ApplicantUserId,
                merchant.Id,
                MerchantMember.RoleMerchantAdmin);
            await _merchantMemberRepository.AddAsync(member, cancellationToken);

            _logger.LogInformation("新建商家入驻申请: MerchantId={MerchantId}", merchant.Id);
            return merchant;
        }

        /// <summary>
        /// 自助新建查重：优先按统一社会信用代码精确匹配，其次按商户名精确匹配（均排除草稿）。
        /// 命中"可认领"商户（未认证且无在职成员）抛 <see cref="MerchantClaimableConflictException"/> 引导改认领；
        /// 命中已认证/已被他人认领商户抛 <see cref="InvalidOperationException"/> 直接拒绝。
        /// </summary>
        private async Task EnsureNoSelfDuplicateAsync(ApplyMerchantCommand request, CancellationToken cancellationToken)
        {
            var trimmedName = request.Name!.Trim();
            var creditCode = string.IsNullOrWhiteSpace(request.UnifiedSocialCreditCode)
                ? null
                : request.UnifiedSocialCreditCode!.Trim();

            var duplicate = creditCode != null
                ? await _merchantRepository.GetByCreditCodeAsync(creditCode, cancellationToken)
                : null;
            duplicate ??= await _merchantRepository.GetByNameAsync(trimmedName, cancellationToken);
            if (duplicate == null) return;

            // 可认领判定与向导第一步/认领门一致：未认证 且 无在职成员
            var claimable = !duplicate.IsVerified;
            if (claimable)
            {
                var activeMembers = await _merchantMemberRepository.GetActiveByMerchantAsync(duplicate.Id, cancellationToken);
                claimable = activeMembers.Count == 0;
            }

            if (claimable)
            {
                _logger.LogInformation("自助新建撞名命中可认领商户，引导改认领: ExistingMerchantId={Id}", duplicate.Id);
                throw new MerchantClaimableConflictException(duplicate.Id, duplicate.Name);
            }

            throw new InvalidOperationException("该商户已存在（同名或同信用代码）且已认证或已被认领，无法重复新建");
        }

        /// <summary>
        /// 模式 claim：认领互联网商家并绑定管理员（仅可认领未认领的互联网来源商家）
        /// </summary>
        private async Task<Merchant> ApplyClaimAsync(ApplyMerchantCommand request, CancellationToken cancellationToken)
        {
            if (!request.ClaimMerchantId.HasValue || request.ClaimMerchantId.Value == Guid.Empty)
            {
                throw new InvalidOperationException("请选择要认领的商家");
            }

            var merchant = await _merchantRepository.GetByIdAsync(request.ClaimMerchantId.Value, cancellationToken);
            if (merchant == null)
            {
                throw new InvalidOperationException("要认领的商家不存在");
            }

            // 改动说明：认领门由"来源=Internet"改为"未认证"——可认领只看 IsVerified（与"是否被互联网覆盖"的
            //   DataSource 轴解耦）。已认证商家不可认领；未认证的开放商家（含互联网来源）均可被真人认领。
            if (merchant.IsVerified)
            {
                throw new InvalidOperationException("该商家已认证，无法认领");
            }

            // 修复 B8：显式检查在职成员，防止并发窗口内重复认领产生双管理员
            var activeMembers = await _merchantMemberRepository.GetActiveByMerchantAsync(merchant.Id, cancellationToken);
            if (activeMembers.Count > 0)
            {
                if (merchant.Status == MerchantStatus.Suspended)
                {
                    // 修复 B7：曾被拒绝的互联网商家再次被认领——解除旧成员关系（原认领人申请失败），
                    // 商户恢复 Pending 重新走审核；否则原认领人将被"已被认领"永久锁死
                    foreach (var oldMember in activeMembers)
                    {
                        oldMember.Remove();
                        await _merchantMemberRepository.UpdateAsync(oldMember, cancellationToken);
                    }
                    merchant.ReopenForClaim();
                    await _merchantRepository.UpdateAsync(merchant, cancellationToken);
                    _logger.LogInformation("曾被拒的商家重新开放认领，旧成员已解除: MerchantId={MerchantId}", merchant.Id);
                }
                else
                {
                    throw new InvalidOperationException("该商家已被他人认领");
                }
            }

            // 改动说明（v2.13.1）：认领即真人全面接管——互联网残留且认领表单未覆盖的字段显式清空
            //   （邮箱/手机号/官网/英文名/经营范围：互联网数据常见字段错位，如邮箱列存着地址），
            //   认领人在信息维护页全新自维护（空=清除语义已支持）；logo 保留（可能是真实品牌图，接管后可换）。
            merchant.UpdateBasicInfo(
                companyName: request.CompanyName ?? merchant.CompanyName,
                unifiedSocialCreditCode: request.UnifiedSocialCreditCode ?? merchant.UnifiedSocialCreditCode,
                description: request.Description ?? merchant.Description,
                businessScope: null,
                logoUrl: merchant.LogoUrl,
                website: null);
            merchant.SetEnglishName(null);

            {
                var c = merchant.Contact;
                // 改动说明（2026-11-30）：命名参数修正——认领语义是「手机/QQ/邮箱清空、保留地址」，
                // 原先按位置传 5 个会让地址落进 email 列
                merchant.UpdateContact(new ContactInfo(
                    contactPerson: request.ContactPerson ?? c?.ContactPerson,
                    phone: request.Phone ?? c?.Phone,
                    mobile: null,
                    qq: null,
                    email: null,
                    address: request.Address ?? c?.Address));
            }

            merchant.SetDataSource(DataSource.FromManual(request.ApplicantUserId.ToString()));
            // 改动说明：标记入驻渠道为 Claim，申请人撤回时据此仅解除成员+退回互联网、不删商户本体
            merchant.MarkApplicationMode(ApplicationMode.Claim);
            // 改动说明（2026-11-30）：认领即入驻申请，Active → Pending 进入统一审核；
            //   否则 approve 因"状态非 Pending"409、材料永远 Pending、认证又缺已审材料，形成死锁
            if (merchant.Status == MerchantStatus.Active)
            {
                merchant.SubmitForClaimReview();
            }
            // 改动说明（v2.16.0）：接管重置经营性数据——清互联网来源在售商品关联、
            //   旧认领人证照（隐私）、待确认邀请（防旧邀请人混入新商户成员）。
            //   含 B7"被拒后重新认领"分支（同走此路径，旧认领人未经审核的数据一律不继承）
            await ApplicantApplicationCleanup.ResetOperationalDataForTakeoverAsync(
                merchant.Id, _merchantBearingRepository, _documentRepository, _invitationRepository, cancellationToken);
            // 改动说明（v2.7.0）：认领向导核对/改选了商家类型则应用（互联网默认类型不代表真人身份声明）
            var claimedType = (MerchantType)request.Type!.Value;
            if (merchant.Type != claimedType)
            {
                merchant.UpdateType(claimedType);
            }

            var member = new MerchantMember(
                request.ApplicantUserId,
                merchant.Id,
                MerchantMember.RoleMerchantAdmin);
            await _merchantMemberRepository.AddAsync(member, cancellationToken);

            _logger.LogInformation("认领互联网商家: MerchantId={MerchantId}", merchant.Id);
            return merchant;
        }
    }
}
