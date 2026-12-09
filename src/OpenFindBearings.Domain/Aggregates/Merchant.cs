using OpenFindBearings.Domain.Abstractions;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Events;
using OpenFindBearings.Domain.Services;
using OpenFindBearings.Domain.ValueObjects;

namespace OpenFindBearings.Domain.Aggregates
{
    /// <summary>
    /// 商家-聚合根
    /// </summary>
    public class Merchant : BaseEntity
    {
        // ============ 基本属性 ============

        /// <summary>
        /// 商家名称（展示用）
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// 公司全称（营业执照上的正式名称）
        /// </summary>
        public string? CompanyName { get; private set; }

        /// <summary>
        /// 英文名称（用于国际化展示）
        /// </summary>
        public string? EnglishName { get; private set; }

        // 改动说明（2026-11-20 拼音检索）：名称与公司全称的检索键在写入时预计算并存列，
        //   查询只做字符串匹配，避免每次搜索全表转换；三列均由 RebuildSearchKeys 统一维护。

        /// <summary>
        /// 全拼检索键（名称 + 公司全称，小写无分隔）
        /// </summary>
        public string? SearchPinyin { get; private set; }

        /// <summary>
        /// 首字母检索键（名称 + 公司全称，小写）
        /// </summary>
        public string? SearchInitials { get; private set; }

        /// <summary>
        /// 模糊归一全拼（zh→z、ch→c、sh→s、ang→an、eng→en、ing→in）
        /// </summary>
        public string? SearchPinyinFuzzy { get; private set; }

        /// <summary>
        /// 统一社会信用代码
        /// </summary>
        public string? UnifiedSocialCreditCode { get; private set; }

        /// <summary>
        /// 商家类型
        /// </summary>
        public MerchantType Type { get; private set; }

        /// <summary>
        /// 联系方式（值对象）
        /// </summary>
        public ContactInfo Contact { get; private set; }

        /// <summary>
        /// 商家简介
        /// </summary>
        public string? Description { get; private set; }

        /// <summary>
        /// 经营范围
        /// </summary>
        public string? BusinessScope { get; private set; }

        /// <summary>
        /// 商家Logo URL
        /// </summary>
        public string? LogoUrl { get; private set; }

        /// <summary>
        /// 商家官网
        /// </summary>
        public string? Website { get; private set; }

        // ============ 认证与等级 ============

        /// <summary>
        /// 是否已通过平台认证
        /// </summary>
        public bool IsVerified { get; private set; }

        /// <summary>
        /// 商户是否已主动申请认证（v2.9.0：申请-审核闭环信号，Admin 认证/驳回后清除；
        /// 认证资格校验以材料矩阵为准，本标记仅作审核队列优先级提示）
        /// </summary>
        public bool VerifyRequested { get; private set; }

        /// <summary>
        /// 认证通过时间
        /// </summary>
        public DateTime? VerifiedAt { get; private set; }

        /// <summary>
        /// 入驻生效时间（审核通过时写入，UTC）。
        /// 改动说明（v1.50.0 入驻统计）：用于区分"互联网同步新增"（CreatedAt）与"入驻新增"（含认领既有商家）；
        /// 为 null 表示尚未入驻生效（互联网/种子/历史未认领数据）。
        /// </summary>
        public DateTime? OnboardedAt { get; private set; }

        /// <summary>
        /// 商家等级
        /// </summary>
        public MerchantGrade Grade { get; private set; }

        /// <summary>
        /// 保级缓冲截止时刻（v2.12.0 等级玩法）：重算发现应降档时先挂此钟（now+宽限天数），
        /// 期内维持原等级与成员 buff；到期后仍不达标才实际降档。升档或无需降级时清空。
        /// 改动说明（v2.19.0 有效期制）：本钟只用于"在售不足"的缓冲，成交维度改由有效期到期结算
        /// </summary>
        public DateTime? GradeGraceUntil { get; private set; }

        /// <summary>
        /// 牌级有效期起（v2.19.0 有效期制）：升档、到期续期或降档时写入（UTC）
        /// </summary>
        public DateTime? GradePeriodStartAt { get; private set; }

        /// <summary>
        /// 牌级有效期止（v2.19.0 有效期制）：到期按本期成交与在售结算，续期则顺延一个周期。
        /// 为空表示尚未起期（认证后由重算服务补起）
        /// </summary>
        public DateTime? GradePeriodEndAt { get; private set; }

        /// <summary>
        /// 商家状态
        /// </summary>
        public MerchantStatus Status { get; private set; }

        /// <summary>
        /// 禁用原因（当 Status = Suspended 时）
        /// </summary>
        public string? SuspensionReason { get; private set; }

        /// <summary>
        /// 入驻渠道标记（Self/Claim/Nomination），用于申请人撤回时决定"删商户"还是"退回互联网"。
        /// 改动说明：新增，默认 None 兼容互联网/种子/历史数据。
        /// </summary>
        public ApplicationMode ApplicationMode { get; private set; }

        // ============ 统计字段 ============

        /// <summary>
        /// 产品总数
        /// </summary>
        public int ProductCount { get; private set; }

        /// <summary>
        /// 关注者数量
        /// </summary>
        public int FollowerCount { get; private set; }

        /// <summary>
        /// 总浏览次数
        /// </summary>
        public int ViewCount { get; private set; }

        // ============ 数据追溯字段 ============

        /// <summary>
        /// 数据来源信息
        /// </summary>
        public DataSource? DataSource { get; private set; }

        /// <summary>
        /// 最后校验时间
        /// </summary>
        public DateTime? LastVerifiedAt { get; private set; }

        /// <summary>
        /// 校验人/系统
        /// </summary>
        public string? VerifiedBy { get; private set; }

        /// <summary>
        /// 是否为已验证数据
        /// </summary>
        public bool IsDataVerified { get; private set; }

        /// <summary>
        /// 数据备注
        /// </summary>
        public string? DataRemark { get; private set; }

        // ============ 导航属性 ============

        // 改动说明：移除 Staff 导航（原 List<User>，依赖已废弃的 User.MerchantId 单值反向关系）；
        //   商户成员改由独立的 MerchantMember 表建模

        /// <summary>
        /// 产品目录
        /// </summary>
        private readonly List<MerchantBearing> _merchantBearings = [];
        public IReadOnlyCollection<MerchantBearing> MerchantBearings => _merchantBearings.AsReadOnly();

        /// <summary>
        /// 关注此商家的用户
        /// </summary>
        private readonly List<UserMerchantFollow> _followedByUsers = [];
        public IReadOnlyCollection<UserMerchantFollow> FollowedByUsers => _followedByUsers.AsReadOnly();

        /// <summary>
        /// 证照材料审核记录（v2.7.0 由"营业执照审核记录"泛化：执照/授权书/厂房照多类型）
        /// 改动说明（v2.8.1）：字段名从 _documents 改为 _merchantDocuments——EF Core 按
        ///   "<下划线+属性名camel>"约定发现 backing field，原名不匹配导致 EF 导航修复
        ///   落到 getter 的 AsReadOnly() 包装上，随单材料 Add 时抛 Collection is read-only
        ///   （_merchantBearings/_followedByUsers 因命名合规从未出问题，即此佐证）
        /// </summary>
        private readonly List<MerchantDocument> _merchantDocuments = [];
        public IReadOnlyCollection<MerchantDocument> MerchantDocuments => _merchantDocuments.AsReadOnly();

        // ============ 构造函数 ============

        /// <summary>
        /// 私有构造函数，仅供EF Core使用
        /// </summary>
        private Merchant() 
        {
            Name = string.Empty;
            Contact = null!;
        }

        /// <summary>
        /// 创建新商家
        /// </summary>
        public Merchant(
            string name,
            MerchantType type,
            ContactInfo contact)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("商家名称不能为空", nameof(name));

            Name = name;
            Type = type;
            Contact = contact ?? throw new ArgumentNullException(nameof(contact));
            // 改动说明（2026-11-20 拼音检索）：新建即生成检索键
            RebuildSearchKeys();
            // 改动说明（v2.18.0 卡级重构）：初始档由"入驻商家"改为档位底"普通"（未认证即无牌级）
            // 改动说明（v2.19.0 有效期制）：Registered 改名 Ordinary，展示为"普通"
            Grade = MerchantGrade.Ordinary;
            Status = MerchantStatus.Pending;  // 新商家默认待审核
        }

        /// <summary>
        /// 创建商家（用于互联网/导入）
        /// </summary>
        public static Merchant CreateFromSource(
            string name,
            MerchantType type,
            ContactInfo contact,
            DataSource dataSource)
        {
            var merchant = new Merchant(name, type, contact);
            merchant.SetDataSource(dataSource);
            return merchant;
        }

        // ============ 基本信息更新 ============

        /// <summary>
        /// 更新基本信息
        /// </summary>
        public void UpdateBasicInfo(
            string? companyName,
            string? unifiedSocialCreditCode,
            string? description,
            string? businessScope,
            string? logoUrl,
            string? website)
        {
            CompanyName = companyName;
            UnifiedSocialCreditCode = unifiedSocialCreditCode;
            Description = description;
            BusinessScope = businessScope;
            LogoUrl = logoUrl;
            Website = website;
            // 改动说明（2026-11-20 拼音检索）：公司名可能变化，检索键随之刷新
            RebuildSearchKeys();
            UpdateTimestamp();
        }

        /// <summary>
        /// 设置英文名称
        /// </summary>
        public void SetEnglishName(string? englishName)
        {
            EnglishName = englishName;
            UpdateTimestamp();
        }

        /// <summary>
        /// 更新商家名称
        /// </summary>
        public void UpdateName(string newName)
        {
            if (string.IsNullOrWhiteSpace(newName))
                throw new ArgumentException("商家名称不能为空", nameof(newName));

            Name = newName;
            // 改动说明（2026-11-20 拼音检索）：改名后检索键必须同步，否则拼音搜不到新名称
            RebuildSearchKeys();
            UpdateTimestamp();
        }

        /// <summary>
        /// 重算拼音检索键（全拼/首字母/模糊归一），名称或公司名变更时调用。
        /// </summary>
        private void RebuildSearchKeys()
        {
            var keys = PinyinSearchText.Build(Name, CompanyName);
            SearchPinyin = keys.Pinyin;
            SearchInitials = keys.Initials;
            SearchPinyinFuzzy = keys.Fuzzy;
        }

        /// <summary>
        /// 重算检索键（供历史数据回填使用）。
        /// 改动说明（2026-11-20）：拼音列上线前的存量商户三列为空，由启动种子调用本方法补齐；
        ///   名称未变化时重复调用结果一致，天然幂等。
        /// </summary>
        public void RefreshSearchKeys() => RebuildSearchKeys();

        /// <summary>
        /// 更新联系方式
        /// </summary>
        public void UpdateContact(ContactInfo newContact)
        {
            Contact = newContact ?? throw new ArgumentNullException(nameof(newContact));
            UpdateTimestamp();
        }

        // ============ 状态管理 ============

        /// <summary>
        /// 审核通过（管理员调用）
        /// </summary>
        public void Approve()
        {
            if (Status != MerchantStatus.Pending)
                throw new InvalidOperationException($"当前状态为 {Status}，无法审核");

            Status = MerchantStatus.Active;
            // 改动说明（v1.50.0 入驻时间）：入驻生效即记时（`??=` 幂等，重复审核不覆盖首次）；
            //   Self/Claim/Nomination 三条入驻路径都经本方法，故认领既有商家（CreatedAt 为老时间）也能被正确计时
            OnboardedAt ??= DateTime.UtcNow;
            UpdateTimestamp();

            // 改动说明：补发"入驻审核通过"事件（站内信订阅者据此通知管理员）
            // 改动说明（2026-12-09 全量测试 G3）：删除此处的 MerchantVerifiedEvent —— 入驻生效与资质认证不同轴，
            //   该事件的唯一订阅者会向商户发「已通过认证」通知，而此刻 IsVerified 仍为 false，属于错误承诺
            AddDomainEvent(new MerchantApprovedEvent(Id, Name));
        }

        /// <summary>
        /// 标记为提名草稿（提名他人为管理员时使用，Draft 状态不可被C端检索、不被互联网数据合并）
        /// </summary>
        public void MarkAsDraft()
        {
            Status = MerchantStatus.Draft;
            UpdateTimestamp();
        }

        /// <summary>
        /// 提交审核（Draft -> Pending，提名被接受后由被提名人补全资料并提交）
        /// </summary>
        public void SubmitForApproval()
        {
            if (Status != MerchantStatus.Draft)
                throw new InvalidOperationException($"当前状态为 {Status}，无法提交审核");

            Status = MerchantStatus.Pending;
            UpdateTimestamp();
        }

        /// <summary>
        /// 认领既有（互联网）商家提交入驻申请（2026-11-30）：Active → Pending。
        /// 认领本质也是一次入驻申请，必须进入待审核状态才能走统一的 Approve（材料级联批准 + 入驻计时）；
        /// 此前认领后仍保持 Active，approve 因"状态非 Pending"返回 409、材料永远 Pending、
        /// 认证接口又因缺已审材料失败，形成死锁。
        /// </summary>
        public void SubmitForClaimReview()
        {
            if (Status != MerchantStatus.Active)
                throw new InvalidOperationException($"当前状态为 {Status}，无法提交认领审核");

            Status = MerchantStatus.Pending;
            UpdateTimestamp();
        }

        /// <summary>
        /// 重新开放认领（修复 B7：曾被拒绝的互联网商家再次被认领时，
        /// 清除拒绝标记恢复为待审核，重新走审核流程）
        /// </summary>
        public void ReopenForClaim()
        {
            if (Status != MerchantStatus.Suspended)
                return;

            Status = MerchantStatus.Pending;
            SuspensionReason = null;
            Activate();  // 基类方法，恢复为有效（拒绝时曾被 Deactivate）
            UpdateTimestamp();
        }

        /// <summary>
        /// 被拒后修改资料重新提交（v2.6.0 新增，self/claim 申请人本人通道）：
        /// 守卫 Suspended（仅被驳回的申请可重提），状态回 Pending、清驳回原因并恢复有效。
        /// 与 ReopenForClaim 的区别：本方法是"原申请人自己改完再交"，成员关系保留不动；
        /// ReopenForClaim 是"他人接盘重认领"，调用前需先解除旧成员。
        /// </summary>
        public void Resubmit()
        {
            if (Status != MerchantStatus.Suspended)
                throw new InvalidOperationException($"当前状态为 {Status}，无法重新提交");

            Status = MerchantStatus.Pending;
            SuspensionReason = null;
            Activate();  // 基类方法，恢复为有效（拒绝时曾被 Deactivate）
            UpdateTimestamp();
        }

        /// <summary>
        /// 更新商家类型（v2.6.0 新增：重提编辑表单允许改类型；建店时 UpdateBasicInfo 不含 Type）
        /// </summary>
        public void UpdateType(MerchantType newType)
        {
            Type = newType;
            UpdateTimestamp();
        }

        /// <summary>
        /// 审核拒绝（管理员调用）
        /// </summary>
        public void Reject(string reason)
        {
            if (Status != MerchantStatus.Pending)
                throw new InvalidOperationException($"当前状态为 {Status}，无法审核");

            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("拒绝原因不能为空", nameof(reason));

            Status = MerchantStatus.Suspended;
            SuspensionReason = reason;
            Deactivate();  // 基类方法
            UpdateTimestamp();

            // 改动说明：补发"入驻审核拒绝"事件，携带原因供站内信正文展示
            AddDomainEvent(new MerchantRejectedEvent(Id, Name, reason));
        }

        /// <summary>
        /// 商户主动申请认证（v2.9.0）：仅置意向标记，资格由调用方按材料矩阵校验；幂等可重复申请
        /// </summary>
        public void RequestVerify()
        {
            if (IsVerified)
                throw new InvalidOperationException("商家已经认证，无需申请");

            VerifyRequested = true;
        }

        /// <summary>
        /// 认证商家
        /// </summary>
        public void Verify(string? verifiedBy = null)
        {
            if (IsVerified)
                throw new InvalidOperationException("商家已经认证");

            IsVerified = true;
            VerifiedAt = DateTime.UtcNow;
            VerifiedBy = verifiedBy;
            // 改动说明（v2.9.0）：认证完成即清除商户的待处理申请标记
            VerifyRequested = false;

            // 改动说明（v2.19.0 审计修复）：认证只解锁牌级门槛，不再在此直接写铜牌——
            // 否则紧随其后的重算读到"原档已是铜牌"，铜牌升档礼永远不会发放；
            // 且认证但在售不足时必须按规则落普通，不能先给铜牌再走保级
            // 认证是在售门槛的解锁条件，档位一律由 IMerchantGradeService 重算决定（认证徽章独立展示 IsVerified）
            // 改动说明（v2.12.0 等级玩法）：认证事件作废历史保级钟（有效期由重算起期）
            GradeGraceUntil = null;

            UpdateTimestamp();

            AddDomainEvent(new MerchantVerifiedEvent(Id, Name));
        }

        /// <summary>
        /// 取消认证
        /// </summary>
        public void Unverify()
        {
            if (!IsVerified)
                throw new InvalidOperationException("商家未认证");

            IsVerified = false;
            VerifiedAt = null;
            // 改动说明（v2.18.0 卡级重构）：认证是牌级的硬前提，撤销认证牌级即回落"普通"
            // （回 Ordinary，后续供给事件会按规则重新上修）。撤销认证属平台执法动作，
            // 不走 v2.12.0 保级缓冲——直接落级并作废保级钟与有效期
            Grade = MerchantGrade.Ordinary;
            GradeGraceUntil = null;
            GradePeriodStartAt = null;
            GradePeriodEndAt = null;
            UpdateTimestamp();

            AddDomainEvent(new MerchantUnverifiedEvent(Id, Name));
        }

        /// <summary>
        /// 更新商家等级
        /// </summary>
        public void UpdateGrade(MerchantGrade newGrade)
        {
            if (newGrade == MerchantGrade.Unknown)
                throw new ArgumentException("等级不能为 Unknown", nameof(newGrade));

            var oldGrade = Grade;
            Grade = newGrade;
            // 改动说明（v2.12.0 等级玩法）：等级一经落档，保级钟随之作废
            // （升档不需要缓冲；到期降档写回新等级后也应保持空钟等下一轮）
            GradeGraceUntil = null;
            // 改动说明（v2.19.0 有效期制）：落档同时作废旧有效期，由重算服务按新档重新起期；
            // 普通（未认证/在售不足）不再持有有效期
            GradePeriodStartAt = null;
            GradePeriodEndAt = null;
            UpdateTimestamp();

            AddDomainEvent(new MerchantGradeChangedEvent(Id, oldGrade, newGrade));
        }

        /// <summary>
        /// 写入牌级有效期（v2.19.0 有效期制）：升档、降档或到期续期时由重算服务调用。
        /// 续期允许起点取原到期日，因此不强制与当前时间相等
        /// </summary>
        /// <param name="startUtc">有效期起（UTC）</param>
        /// <param name="endUtc">有效期止（UTC，必须晚于起点）</param>
        public void SetGradePeriod(DateTime startUtc, DateTime endUtc)
        {
            if (endUtc <= startUtc)
                throw new ArgumentException("有效期止必须晚于有效期起", nameof(endUtc));

            GradePeriodStartAt = startUtc;
            GradePeriodEndAt = endUtc;
            UpdateTimestamp();
        }

        /// <summary>
        /// 挂起/清除保级缓冲（v2.12.0 等级玩法）：传时刻=重算发现不达标先挂钟保级，
        /// 商户端展示倒计时与回升指引；传 null=恢复达标或已落级后清钟
        /// </summary>
        /// <param name="graceUntilUtc">保级截止时刻（UTC；null=清除）</param>
        public void SetGradeGraceUntil(DateTime? graceUntilUtc)
        {
            GradeGraceUntil = graceUntilUtc;
            UpdateTimestamp();
        }

        /// <summary>
        /// 禁用商家（管理员强制禁用）
        /// </summary>
        public void Suspend(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("禁用原因不能为空", nameof(reason));

            if (Status == MerchantStatus.Suspended)
                return;

            Status = MerchantStatus.Suspended;
            SuspensionReason = reason;
            Deactivate();  // 基类方法
            UpdateTimestamp();
        }

        /// <summary>
        /// 启用商家
        /// </summary>
        public void ActivateMerchant()
        {
            if (Status == MerchantStatus.Active)
                return;

            Status = MerchantStatus.Active;
            SuspensionReason = null;
            Activate();  // 基类方法
            UpdateTimestamp();
        }

        /// <summary>
        /// 标记入驻渠道（Self/Claim/Nomination），供申请人撤回时判定清理策略
        /// </summary>
        public void MarkApplicationMode(ApplicationMode mode)
        {
            ApplicationMode = mode;
            UpdateTimestamp();
        }

        /// <summary>
        /// 认领撤回：把商户退回"互联网自有"状态——来源退回 Internet（重新可被 互联网数据覆盖、重新进入认领池），
        /// 渠道标记归 None。改动说明：认领时曾置 Manual 以护住认领人编辑，撤回后应还原为可被互联网刷写。
        /// </summary>
        /// <param name="internetSiteName">回退后归属的互联网站点名（占位标识即可）</param>
        public void RevertClaimedToInternet(string internetSiteName)
        {
            SetDataSource(DataSource.FromInternet(internetSiteName));
            ApplicationMode = ApplicationMode.None;
            UpdateTimestamp();
        }

        /// <summary>
        /// 解除归属回公海（v2.17.0 商户关店/Admin 强制解除）：Active→Pending + 认领相关轴全部重置，
        /// 实体存在性交还互联网管线裁判（互联网数据刷新 重置 staging 行后，下轮互联网经
        /// DataSource=Internet 覆盖通道刷新；源头页面消亡则自然不再更新）。
        /// 成员/商品/证照/邀请/纠错等关联行由 ApplicantApplicationCleanup.ResetOperationalDataForReleaseAsync 清理（聚合外职责）。
        /// 保留轴：CompanyName/UnifiedSocialCreditCode/Type/Description/Logo——入驻审批已核实或属公开信息，
        ///   互联网数据覆盖通道不会回填这些字段，清掉反而丢失经核实的主体信息且误导预填。
        /// 清空轴：Contact 全部（上一任认领人私人联系方式，管线刷新前不得在公海暴露——隐私止血）、
        ///   Website（认领人自填且 互联网数据不回填，错误值会误导买家）。
        /// </summary>
        /// <param name="internetSiteName">回退后归属的互联网站点占位标识</param>
        public void ReleaseToPool(string internetSiteName = "released")
        {
            // 守卫：仅生效商户可释放；Pending 走撤回、Suspended 走删申请，三态入口不混用
            if (Status != MerchantStatus.Active)
            {
                throw new InvalidOperationException($"仅生效商户可解除归属，当前状态：{Status}");
            }

            Status = MerchantStatus.Pending; // 公海待认领态：重新认领提交后必再走审核（与互联网新商户同构）
            IsActive = true;                 // 保持搜索可见（公海商户可被发现/认领）
            RevertClaimedToInternet(internetSiteName); // DataSource 回 Internet + ApplicationMode 归 None

            // 认证轴重置：认领期获得的认证状态/申请标记/等级不带入公海
            if (IsVerified)
            {
                Unverify(); // Unverify 未认证时抛异常，条件调用；内部清 VerifiedAt
            }
            else
            {
                VerifiedAt = null;
            }
            VerifyRequested = false;
            // 改动说明（v2.18.0 卡级重构）：枚举单调后"高于普通"即持牌级，回海域一律落回普通
            if (Grade > MerchantGrade.Ordinary)
            {
                UpdateGrade(MerchantGrade.Ordinary);
            }

            // 数据核验轴重置：上一任认领期留下的"已核验"标记与新互联网商户（天然 false）区分，必须清
            IsDataVerified = false;
            LastVerifiedAt = null;
            VerifiedBy = null;
            DataRemark = null;

            // 认领人覆写的联系方式与官网清空（隐私+误导止血，互联网数据管线刷新前保持空白）
            Contact = new ContactInfo();
            Website = null;

            // 商品关联由 helper ExecuteDelete 清理（绕过导航），计数直接归零
            ProductCount = 0;

            UpdateTimestamp();
        }

        // 改动说明：移除原"员工管理"节（AddStaff/RemoveStaff + _staff 集合）——
        //   它们依赖已废弃的 User.MerchantId 单值关系；商户成员改由 MerchantMember 成员表承载（见成员仓储与端点）

        // ============ 产品管理 ============

        /// <summary>
        /// 添加产品关联
        /// </summary>
        internal void AddMerchantBearing(MerchantBearing merchantBearing)
        {
            if (merchantBearing == null)
                throw new ArgumentNullException(nameof(merchantBearing));

            if (!_merchantBearings.Any(mb => mb.BearingId == merchantBearing.BearingId))
            {
                _merchantBearings.Add(merchantBearing);
                UpdateProductCount();
                UpdateTimestamp();
            }
        }

        /// <summary>
        /// 移除产品关联
        /// </summary>
        internal void RemoveMerchantBearing(Guid bearingId)
        {
            var mb = _merchantBearings.FirstOrDefault(x => x.BearingId == bearingId);
            if (mb != null)
            {
                _merchantBearings.Remove(mb);
                UpdateProductCount();
                UpdateTimestamp();
            }
        }

        /// <summary>
        /// 更新产品数量统计
        /// </summary>
        private void UpdateProductCount()
        {
            // v2.15.0 状态统一：在售数 = 审核通过且出售中
            ProductCount = _merchantBearings.Count(mb => mb.ReviewStatus == ListingReviewStatus.Approved && mb.SaleState == SaleState.OnSale);
        }

        // ============ 关注计数 ============

        /// <summary>
        /// 关注/取关时维护粉丝计数（对外展示的店铺热度指标）。
        /// 改动说明：原 AddFollower/RemoveFollower 依赖已加载的 _followedByUsers 导航集合重算计数，
        ///   但两者自引入起从未被任何命令调用（关注只写连接表），导致 FollowerCount 恒为 0；
        ///   改为按增量调整，由关注/取关处理器加载商户后调用，随同一 UnitOfWork 落库，避免读写分叉。
        /// </summary>
        /// <param name="delta">增量：关注 +1，取关 -1</param>
        public void AdjustFollowerCount(int delta)
        {
            if (delta == 0)
                return;

            FollowerCount = Math.Max(0, FollowerCount + delta);
            UpdateTimestamp();
        }

        // ============ 统计更新 ============

        /// <summary>
        /// 增加浏览次数
        /// </summary>
        public void IncrementViewCount()
        {
            ViewCount++;
            UpdateTimestamp();
        }

        // ============ 数据来源管理 ============

        /// <summary>
        /// 设置数据来源
        /// </summary>
        public void SetDataSource(DataSource dataSource)
        {
            DataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
            UpdateTimestamp();
        }

        /// <summary>
        /// 标记数据为已验证
        /// </summary>
        public void MarkDataAsVerified(string? verifiedBy = null)
        {
            IsDataVerified = true;
            LastVerifiedAt = DateTime.UtcNow;
            VerifiedBy = verifiedBy;
            UpdateTimestamp();
        }

        /// <summary>
        /// 添加数据备注
        /// </summary>
        public void AddDataRemark(string remark)
        {
            if (string.IsNullOrWhiteSpace(remark))
                throw new ArgumentException("备注不能为空", nameof(remark));

            DataRemark = string.IsNullOrEmpty(DataRemark)
                ? remark
                : $"{DataRemark}; {remark}";
            UpdateTimestamp();
        }

        // ============ 查询方法 ============

        /// <summary>
        /// 获取商家摘要
        /// </summary>
        public string GetSummary()
        {
            var parts = new List<string> { Name };
            if (IsVerified) parts.Add("[已认证]");
            // 改动说明（v2.13.0）：展示名已自带"商家"后缀，原拼接产生"入驻商家商家"，去掉多余后缀
            parts.Add(GetGradeDisplayName());
            parts.Add($"{ProductCount}个产品");
            return string.Join(" | ", parts);
        }

        /// <summary>
        /// 判断是否有效商家
        /// </summary>
        public bool IsValid => Status == MerchantStatus.Active && IsActive;

        /// <summary>
        /// 获取商家类型显示名称
        /// </summary>
        public string GetMerchantTypeDisplayName() => Type switch
        {
            MerchantType.Manufacturer => "生产厂家",
            MerchantType.AuthorizedDealer => "授权经销商",
            MerchantType.Distributor => "分销商",
            MerchantType.Trader => "贸易商",
            _ => "其他"
        };

        /// <summary>
        /// 获取商家等级显示名称
        /// </summary>
        public string GetGradeDisplayName() => Grade switch
        {
            // 改动说明（v2.19.0 有效期制）：展示名由"卡"改"牌"（普通/铜牌/银牌/金牌），
            // 认证不再是档位名（认证徽章由 IsVerified 独立展示）
            MerchantGrade.Ordinary => "普通",
            MerchantGrade.Bronze => "铜牌",
            MerchantGrade.Silver => "银牌",
            MerchantGrade.Gold => "金牌",
            _ => "未定级"
        };
    }
}
