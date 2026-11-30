using MediatR;
using Microsoft.AspNetCore.Mvc;
using OpenFindBearings.Api.Extensions;
using OpenFindBearings.Api.Helpers;
using OpenFindBearings.Api.Services;
using OpenFindBearings.Application.Queries.Points.GetPointRules;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Domain.Enums;
using OpenFindBearings.Domain.Services;
using OpenFindBearings.Domain.Repositories;

namespace OpenFindBearings.Api.Endpoints
{
    /// <summary>
    /// 积分接口（v1.32.0 积分底座）：个人端（账户/签到/流水）+ Admin 端（规则配置，分值调整实时生效不发版）
    /// </summary>
    public static class PointsEndpoints
    {
        /// <summary>
        /// 映射积分端点
        /// </summary>
        public static void MapPointsEndpoints(this IEndpointRouteBuilder app)
        {
            // ============ 个人端（登录用户） ============
            var group = app.MapGroup("/api/points").RequireAuthorization();

            /// <summary>
            /// 积分账户概览：余额/累计/今日签到状态/连续天数（我的页积分卡与签到按钮数据源）
            /// </summary>
            group.MapGet("/account", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IPointAccountRepository accountRepository,
                [FromServices] IPointTransactionRepository transactionRepository,
                [FromServices] IPointLevelRepository levelRepository,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var userId = currentUser.UserId.Value;
                var account = await accountRepository.GetByUserIdAsync(userId);
                var todayCheckedIn = await transactionRepository.ExistsBizIdAsync(
                    $"checkin:{userId:N}:{BusinessClock.DateKey}");

                // 改动说明（v2.7.0 G7）：按累计获得积分落档；无账户=等级 1
                // 改动说明（v2.12.0 等级玩法）：档位即段位（青铜~王者），增发下一档三字段
                // nextLevelMin/nextLevelName/nextLevelBonus——积分页进度条与"距升 X 还差 Y 币"文案数据源
                var levels = await levelRepository.GetEnabledAsync();
                var totalEarned = account?.TotalEarned ?? 0;
                var level = levels.LastOrDefault(l => l.MinTotalEarned <= totalEarned);
                var nextLevel = levels.FirstOrDefault(l => l.MinTotalEarned > totalEarned);

                return ApiResponseHelper.Ok(new
                {
                    balance = account?.Balance ?? 0,
                    totalEarned,
                    totalSpent = account?.TotalSpent ?? 0,
                    todayCheckedIn,
                    consecutiveDays = account?.ConsecutiveCheckinDays ?? 0,
                    level = level?.Level ?? 1,
                    levelName = level?.Name ?? PointLevel.DefaultName,
                    nextLevelMin = nextLevel?.MinTotalEarned,
                    nextLevelName = nextLevel?.Name,
                    nextLevelBonus = nextLevel?.LevelUpBonus,
                    // v1.36.1：下发业务日界偏移——前端日期条/对勾按此换算，防管理员改配置后前端硬编码 +8 漂移
                    tzOffsetHours = (int)BusinessClock.Offset.TotalHours
                }, httpContext: httpContext);
            })
            .WithName("GetPointAccount")
            .WithSummary("积分账户概览")
            .WithDescription("余额、累计、今日签到状态与连续签到天数");

            /// <summary>
            /// 段位阶梯表（v2.13.0 段位详情页）：全部启用档位 + 本人累计落档与已领升档礼标记。
            /// 已领口径=流水 bizId levelup:{userId}:{lv} 存在（与发放侧同键判定，天然终身一次一致）
            /// </summary>
            group.MapGet("/levels", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IPointLevelRepository levelRepository,
                [FromServices] IPointAccountRepository accountRepository,
                [FromServices] IPointTransactionRepository transactionRepository,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var userId = currentUser.UserId.Value;
                var levels = await levelRepository.GetEnabledAsync(cancellationToken);
                var account = await accountRepository.GetByUserIdAsync(userId, cancellationToken);
                var totalEarned = account?.TotalEarned ?? 0;
                var current = levels.LastOrDefault(l => l.MinTotalEarned <= totalEarned);

                // 逐档查已领（≤10 次唯一索引点查，档位表规模有界）
                var claimed = new List<int>();
                foreach (var l in levels.Where(l => l.Level >= 2 && l.LevelUpBonus > 0))
                {
                    if (await transactionRepository.ExistsBizIdAsync($"levelup:{userId:N}:{l.Level}", cancellationToken))
                        claimed.Add(l.Level);
                }

                return ApiResponseHelper.Ok(new
                {
                    totalEarned,
                    currentLevel = current?.Level ?? 1,
                    currentLevelName = current?.Name ?? PointLevel.DefaultName,
                    levels = levels.Select(l => new
                    {
                        level = l.Level,
                        name = l.Name,
                        minTotalEarned = l.MinTotalEarned,
                        levelUpBonus = l.LevelUpBonus,
                        reached = l.MinTotalEarned <= totalEarned,
                        bonusClaimed = claimed.Contains(l.Level)
                    })
                }, httpContext: httpContext);
            })
            .WithName("GetMyPointLevels")
            .WithSummary("段位阶梯表")
            .WithDescription("段位详情页数据源：全档位+本人落档与升档礼已领标记");

            /// <summary>
            /// 每日签到：阶梯分值实时计算，同日重复返回已签状态（幂等）
            /// </summary>
            group.MapPost("/checkin", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IPointsService pointsService,
                [FromServices] IAchievementService achievementService,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var result = await pointsService.CheckinAsync(currentUser.UserId.Value);

                // 改动说明（v2.1.0 成就子系统）：签到成功后驱动忠诚类成就（连签仪表+签到总数计数）；
                // 成就失败绝不影响签到主流程；新点亮键回传供前端 toast
                var unlocked = new List<string>();
                if (!result.AlreadyCheckedIn)
                {
                    try
                    {
                        unlocked.AddRange(await achievementService.SetGaugeAsync(
                            Domain.Entities.AchievementScope.Personal, currentUser.UserId.Value,
                            AchievementMetricKeys.CheckinStreak, result.ConsecutiveDays));
                        unlocked.AddRange(await achievementService.IncrementAsync(
                            Domain.Entities.AchievementScope.Personal, currentUser.UserId.Value,
                            AchievementMetricKeys.CheckinTotal, 1));
                    }
                    catch { /* 成就为旁路增强，吞掉不反噬签到 */ }

                    // 改动说明（v2.7.0 G2 三件套）：签到是三项之一，成功后触发补发判定
                    // （应答/纠错已发生时，此处一次性补齐 combo；未完成则静默跳过）
                    await pointsService.TryGrantDailyComboAsync(currentUser.UserId.Value, httpContext.RequestAborted);
                }

                return ApiResponseHelper.Ok(new
                {
                    amount = result.Amount,
                    consecutiveDays = result.ConsecutiveDays,
                    alreadyCheckedIn = result.AlreadyCheckedIn,
                    // v2.8.0 G1：暴击倍数（1=无暴击 / 2=双倍 / 5=传说），前端播动画
                    critMultiplier = result.CritMultiplier,
                    unlockedAchievements = unlocked,
                    // 改动说明（v2.12.0 等级玩法）：签到后最终段位 + 是否跨档（含升档礼推档），
                    // leveledUp=true 前端播"恭喜升级"toast；已签重复请求为 null 不播
                    level = result.Level,
                    levelName = result.LevelName,
                    leveledUp = result.LeveledUp
                }, httpContext: httpContext);
            })
            .WithName("DailyCheckin")
            .WithSummary("每日签到")
            .WithDescription("主动签到得阶梯积分，连续天数越多分值越高（封顶末档）");

            /// <summary>
            /// 积分流水分页（明细页数据源，时间倒序）
            /// </summary>
            group.MapGet("/transactions", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IPointTransactionRepository transactionRepository,
                HttpContext httpContext,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 20) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                // 改动说明（2026-11-29 修复）：查询用钳制后的值，回传也必须用同一个值，
                // 否则 pageSize=-1/1000 时响应体与实际条数不符（page 为负还会直接 500）
                var safePage = page < 1 ? 1 : page;
                var safePageSize = pageSize < 1 ? 20 : (pageSize > 100 ? 100 : pageSize);
                var (items, total) = await transactionRepository.GetByUserAsync(
                    currentUser.UserId.Value, safePage, safePageSize);
                return ApiResponseHelper.Paged(items.Select(t => new
                {
                    id = t.Id,
                    direction = t.Direction,
                    grantType = t.GrantType,
                    amount = t.Amount,
                    balanceAfter = t.BalanceAfter,
                    remark = t.Remark,
                    createdAt = t.CreatedAt
                }).ToList(), total, safePage, safePageSize, httpContext: httpContext);
            })
            .WithName("GetPointTransactions")
            .WithSummary("积分流水")
            .WithDescription("个人积分收支明细分页");

            /// <summary>
            /// 赚分任务清单（v1.33.0 任务中心数据源）：启用中的规则 + 本人完成态。
            /// 完成态口径：daily 类看今日流水、once 类看历史流水；映射在代码（新 grantType
            /// 本就要写消费场景代码，规则表只管分值不管语义）
            /// </summary>
            group.MapGet("/tasks", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IPointGrantRuleRepository ruleRepository,
                [FromServices] IPointTransactionRepository transactionRepository,
                HttpContext httpContext) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var userId = currentUser.UserId.Value;
                var rules = await ruleRepository.GetAllAsync();
                var todayStart = BusinessClock.TodayUtc;
                var doneToday = await transactionRepository.GetGrantTypesAsync(userId, todayStart);
                var doneEver = await transactionRepository.GetGrantTypesAsync(userId, null);
                // 改动说明（v1.34.0）：daily 任务今日完成次数（任务中心显示"今日 n/上限"）
                var countsToday = await transactionRepository.GetGrantCountsAsync(userId, todayStart);

                // 任务节奏类型：daily=每日可完成 / once=一次性
                var dailyTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    PointTransaction.TypeDailyLogin, PointTransaction.TypeDailyCheckin, PointTransaction.TypeCorrectionAdopted,
                    // 改动说明（v2.7.0 G2）：三件套每日可完成（今日已完成=combo 已发放）
                    PointTransaction.TypeDailyCombo
                };

                // 改动说明（v1.36.1）：寻货加量两条规则是**消费定价**不是赚分任务，
                // 从任务清单过滤（Admin 规则页保留可调价）；否则任务中心出现"自动发放"的伪任务
                // 改动说明（v2.6.0 M3）：merchant_task 是集体任务 Job 结算的被动发放（个人无对应动作），
                // 同口径过滤——它的展示面是商家集体任务卡
                // 改动说明（v2.12.0 等级玩法）：level_up_bonus 升档礼随跨档自动到账（个人无主动动作），
                // 展示面是段位进度条与流水，同口径过滤
                var pricingOnlyTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "sourcing_publish_bonus", "sourcing_respond_bonus", PointTransaction.TypeMerchantTask,
                    PointTransaction.TypeLevelUpBonus
                };

                var tasks = rules.Where(r => r.IsEnabled && !pricingOnlyTypes.Contains(r.GrantType)).Select(r =>
                {
                    var isDaily = dailyTypes.Contains(r.GrantType);
                    return new
                    {
                        grantType = r.GrantType,
                        displayName = r.DisplayName,
                        amount = r.Amount,
                        description = r.Description,
                        // 阶梯动作返回起步分值+阶梯数组，前端可展示"最高 X 分"
                        ladder = PointTaskHelper.ParseLadder(r.LadderJson),
                        daily = isDaily,
                        done = isDaily ? doneToday.Contains(r.GrantType) : doneEver.Contains(r.GrantType),
                        // 今日完成次数与每日上限（daily 有意义；limit=0 表示不限）
                        count = countsToday.TryGetValue(r.GrantType, out var cnt) ? cnt : 0,
                        limit = r.DailyLimit
                    };
                }).ToList();
                return ApiResponseHelper.Ok(tasks, httpContext: httpContext);
            })
            .WithName("GetPointTasks")
            .WithSummary("赚分任务清单")
            .WithDescription("任务中心数据源：启用规则+完成态（daily 看今日、once 看历史）");

            /// <summary>
            /// 商家福利卡（v2.5.0 商家经济）：缺省答"我的最佳商家给我什么 buff"（个人视角，散人 grade=0 空清单）；
            /// 改动说明（v2.6.0 任务中心拆分）：merchantId 显式指定时答"本店给成员什么 buff"（商家管理页视角），
            /// 校验请求者为该商家在职成员（防窥探他店经营数据）
            /// </summary>
            group.MapGet("/merchant-buff", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMerchantGradeService grades,
                [FromServices] IMerchantRepository merchantRepository,
                [FromServices] IMerchantMemberRepository memberRepository,
                [FromServices] ISystemConfigRepository configs,
                HttpContext httpContext,
                [FromQuery] Guid? merchantId = null) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                int grade;
                Guid? viewId;
                string? viewName;
                DateTime? graceUntil = null;
                if (merchantId.HasValue)
                {
                    var membership = await memberRepository.GetActiveByUserAndMerchantAsync(
                        currentUser.UserId.Value, merchantId.Value, httpContext.RequestAborted);
                    if (membership == null)
                        return ApiResponseHelper.Forbidden("仅该商家在职成员可查看其福利数据", httpContext);
                    var merchant = await merchantRepository.GetByIdAsync(merchantId.Value, httpContext.RequestAborted);
                    if (merchant == null)
                        return ApiResponseHelper.NotFound("商家不存在", httpContext);
                    grade = (int)merchant.Grade;
                    viewId = merchant.Id;
                    viewName = merchant.Name;
                    // 改动说明（v2.12.0 等级玩法）：本店视角透出保级截止钟（Taro 掉级倒计时卡）
                    graceUntil = merchant.GradeGraceUntil;
                }
                else
                {
                    var best = await grades.GetBestForUserAsync(currentUser.UserId.Value, httpContext.RequestAborted);
                    grade = best?.Grade ?? 0;
                    viewId = best?.MerchantId;
                    viewName = best?.MerchantName;
                }

                var rank = OpenFindBearings.Application.Services.MerchantBuffs.Rank(grade);
                // 改动说明（v2.19.0 有效期制）：升级引导改为"本有效期成交"，阈值取 SystemConfig 同源配置
                var hintSilverMin = await configs.GetValueAsync<int?>(
                    MerchantGradeSettings.SilverDealMinKey, null) ?? MerchantGradeSettings.SilverDealMinDefault;
                var hintGoldMin = await configs.GetValueAsync<int?>(
                    MerchantGradeSettings.GoldDealMinKey, null) ?? MerchantGradeSettings.GoldDealMinDefault;
                // 改动说明（v2.19.0 审计修复）：普通档已无任何成员加成，升级提示不再承诺签到/登录/纠错加成，
                // 改为与规则页同口径的"认证 + 在售达标入铜牌"
                var hintOnSaleMin = await configs.GetValueAsync<int?>(
                    MerchantGradeSettings.GradeOnSaleMinKey, null) ?? MerchantGradeSettings.GradeOnSaleMinDefault;
                string nextHint = rank switch
                {
                    0 => $"完成商家认证且在售 ≥ {hintOnSaleMin} 件入铜牌：签到 +1、应答额度 +1/日、纠错 +10%",
                    1 => $"完成商家认证且在售 ≥ {hintOnSaleMin} 件入铜牌：签到 +1、应答额度 +1/日、纠错 +10%",
                    2 => $"在售达标且本期成交 ≥ {hintSilverMin} 次升银牌：纠错 +20%、应答 +3/日、置顶 9 折",
                    3 => $"本期成交 ≥ {hintGoldMin} 次升金牌：纠错 +25%、应答 +5/日、置顶 8 折",
                    _ => "已达最高等级"
                };

                // 改动说明（v2.12.0 等级玩法）：透出下一档升档礼金额（终身一次，商家金），
                // 与等级重算服务同源配置；已达最高档为 null
                async Task<int> BonusAsync(string key, int fallback)
                {
                    var v = await configs.GetValueAsync<int?>(key, null);
                    return v.HasValue && v.Value >= 0 ? v.Value : fallback;
                }

                // 改动说明（v2.13.2 配置收口）：键/默认值走 MerchantGradeSettings，与等级重算服务同源
                int? gradeUpBonus = rank switch
                {
                    < 1 => null,
                    1 => await BonusAsync(MerchantGradeSettings.BonusLv2Key, MerchantGradeSettings.BonusLv2Default),
                    2 => await BonusAsync(MerchantGradeSettings.BonusLv3Key, MerchantGradeSettings.BonusLv3Default),
                    3 => await BonusAsync(MerchantGradeSettings.BonusLv4Key, MerchantGradeSettings.BonusLv4Default),
                    _ => null
                };
                return ApiResponseHelper.Ok(new
                {
                    merchantId = viewId,
                    merchantName = viewName,
                    grade,
                    rank,
                    labels = OpenFindBearings.Application.Services.MerchantBuffs.BuffLabels(grade),
                    nextHint,
                    gradeUpBonus,
                    graceUntil
                }, httpContext: httpContext);
            })
            .WithName("GetMerchantBuff")
            .WithSummary("商家福利卡")
            .WithDescription("成员被动加成数据源：等级/福利清单/升级提示（散人为空；merchantId=本店视角需在职成员）");

            /// <summary>
            /// 商家牌级详情（v2.19.0 有效期制）：当前牌级 + 有效期（起止与本期成交）+ 在售进度 + 下一档门槛
            /// + 到期降档预告 + 四档阶梯条件与升档礼 + 已领档 + 在售保级钟。
            /// 校验请求者为该商家在职成员（与福利卡本店视角同口径，防窥探他店经营数据）
            /// </summary>
            group.MapGet("/merchant-grade", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMerchantMemberRepository memberRepository,
                [FromServices] IMerchantRepository merchantRepository,
                [FromServices] IMerchantBearingRepository bearingRepository,
                [FromServices] ISourcingResponseRepository responseRepository,
                [FromServices] IMerchantPointTransactionRepository treasuryTxRepository,
                [FromServices] ISystemConfigRepository configs,
                [FromQuery] Guid merchantId,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                var membership = await memberRepository.GetActiveByUserAndMerchantAsync(
                    currentUser.UserId.Value, merchantId, cancellationToken);
                if (membership == null)
                    return ApiResponseHelper.Forbidden("仅该商家在职成员可查看其等级详情", httpContext);
                var merchant = await merchantRepository.GetByIdAsync(merchantId, cancellationToken);
                if (merchant == null)
                    return ApiResponseHelper.NotFound("商家不存在", httpContext);

                // 规则输入与 MerchantGradeService 同源：认证门槛 + 实时"公域可见在售"明细数 + 本有效期成交次数
                // 改动说明（v2.19.0）：成交从有效期起点起算，不再是"最近 N 天"滚动窗口
                var onSaleCount = (await bearingRepository.GetMatchableByMerchantAsync(merchantId, cancellationToken)).Count();
                var periodDays = await ReadIntConfigAsync(configs, MerchantGradeSettings.WindowDaysKey, MerchantGradeSettings.WindowDaysDefault);
                var graceDays = await ReadIntConfigAsync(configs, MerchantGradeSettings.GraceDaysKey, MerchantGradeSettings.GraceDaysDefault);
                var periodStartAt = merchant.GradePeriodStartAt;
                var periodEndAt = merchant.GradePeriodEndAt;
                var dealCount = await responseRepository.GetCountedDealCountAsync(
                    merchantId, periodStartAt ?? DateTime.UtcNow, cancellationToken);
                var onSaleMin = await ReadIntConfigAsync(configs, MerchantGradeSettings.GradeOnSaleMinKey, MerchantGradeSettings.GradeOnSaleMinDefault);
                var silverDealMin = await ReadIntConfigAsync(configs, MerchantGradeSettings.SilverDealMinKey, MerchantGradeSettings.SilverDealMinDefault);
                var goldDealMin = await ReadIntConfigAsync(configs, MerchantGradeSettings.GoldDealMinKey, MerchantGradeSettings.GoldDealMinDefault);
                var bonusLv2 = await ReadIntConfigAsync(configs, MerchantGradeSettings.BonusLv2Key, MerchantGradeSettings.BonusLv2Default);
                var bonusLv3 = await ReadIntConfigAsync(configs, MerchantGradeSettings.BonusLv3Key, MerchantGradeSettings.BonusLv3Default);
                var bonusLv4 = await ReadIntConfigAsync(configs, MerchantGradeSettings.BonusLv4Key, MerchantGradeSettings.BonusLv4Default);

                // 已领升档礼档：流水 bizId gradeup:{merchantId}:{rank} 存在（终身一次，复升不重发）
                var claimedRanks = new List<int>();
                foreach (var rank in new[] { 2, 3, 4 })
                {
                    if (await treasuryTxRepository.ExistsBizIdAsync($"gradeup:{merchantId:N}:{rank}", cancellationToken))
                        claimedRanks.Add(rank);
                }

                var rank2 = OpenFindBearings.Application.Services.MerchantBuffs.Rank((int)merchant.Grade);
                // 当前档保级所需的本期成交次数（铜牌无成交要求）
                var requiredDeals = rank2 switch { 3 => silverDealMin, 4 => goldDealMin, _ => 0 };

                // 距下一档（v2.19.0）：普通 → 铜牌（只差认证与在售）；铜牌 → 银牌；银牌 → 金牌；
                // 金牌已达顶不再有下一档。返回缺什么，由 Taro 渲染"距下一档还差 X"
                object? nextTier = null;
                if (rank2 == 1)
                    nextTier = new { grade = (int)MerchantGrade.Bronze, label = "铜牌", requiredOnSale = onSaleMin, requiredDeals = 0, metOnSale = onSaleCount >= onSaleMin, metDeals = true };
                else if (rank2 == 2)
                    nextTier = new { grade = (int)MerchantGrade.Silver, label = "银牌", requiredOnSale = onSaleMin, requiredDeals = silverDealMin, metOnSale = onSaleCount >= onSaleMin, metDeals = dealCount >= silverDealMin };
                else if (rank2 == 3)
                    nextTier = new { grade = (int)MerchantGrade.Gold, label = "金牌", requiredOnSale = onSaleMin, requiredDeals = goldDealMin, metOnSale = onSaleCount >= onSaleMin, metDeals = dealCount >= goldDealMin };

                // 到期降档预告：在售不足直接落普通；否则按本期成交能支撑的最高档（到期结算时才落）
                int? downgradeTo = null;
                if (rank2 >= 2)
                {
                    if (onSaleCount < onSaleMin)
                    {
                        downgradeTo = (int)MerchantGrade.Ordinary;
                    }
                    else if (dealCount < requiredDeals)
                    {
                        var capRank = dealCount >= goldDealMin ? 4 : dealCount >= silverDealMin ? 3 : 2;
                        if (capRank < rank2)
                            downgradeTo = capRank;
                    }
                }

                return ApiResponseHelper.Ok(new
                {
                    merchantId = merchant.Id,
                    merchantName = merchant.Name,
                    grade = (int)merchant.Grade,
                    rank = rank2,
                    gradeDisplay = merchant.GetGradeDisplayName(),
                    isVerified = merchant.IsVerified,
                    onSaleCount,
                    dealCount,
                    requiredDeals,
                    periodDays,
                    graceDays,
                    periodStartAt,
                    periodEndAt,
                    onSaleMin,
                    silverDealMin,
                    goldDealMin,
                    bonusLv2,
                    bonusLv3,
                    bonusLv4,
                    claimedRanks,
                    nextTier,
                    downgradeTo,
                    graceUntil = merchant.GradeGraceUntil,
                    labels = OpenFindBearings.Application.Services.MerchantBuffs.BuffLabels((int)merchant.Grade)
                }, httpContext: httpContext);
            })
            .WithName("GetMerchantGrade")
            .WithSummary("商家牌级详情")
            .WithDescription("商家牌级页数据源：有效期（起止/本期成交）+ 在售/成交进度 + 四档阶梯 + 升档礼已领 + 保级钟 + 到期降档预告（在职成员可见）");

            /// <summary>
            /// 商家牌级规则（v2.19.0 有效期制）：公开只读，供移动端"等级规则"页与未登录访客查看。
            /// 阈值、有效期与保级天数全部取 SystemConfig，前端不硬编码，Admin 调参后规则页同步变化
            /// </summary>
            app.MapGet("/api/points/merchant-grade/rules", async (
                [FromServices] ISystemConfigRepository configs,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var onSaleMin = await ReadIntConfigAsync(configs, MerchantGradeSettings.GradeOnSaleMinKey, MerchantGradeSettings.GradeOnSaleMinDefault);
                var silverDealMin = await ReadIntConfigAsync(configs, MerchantGradeSettings.SilverDealMinKey, MerchantGradeSettings.SilverDealMinDefault);
                var goldDealMin = await ReadIntConfigAsync(configs, MerchantGradeSettings.GoldDealMinKey, MerchantGradeSettings.GoldDealMinDefault);
                var periodDays = await ReadIntConfigAsync(configs, MerchantGradeSettings.WindowDaysKey, MerchantGradeSettings.WindowDaysDefault);
                var graceDays = await ReadIntConfigAsync(configs, MerchantGradeSettings.GraceDaysKey, MerchantGradeSettings.GraceDaysDefault);
                var bonusLv2 = await ReadIntConfigAsync(configs, MerchantGradeSettings.BonusLv2Key, MerchantGradeSettings.BonusLv2Default);
                var bonusLv3 = await ReadIntConfigAsync(configs, MerchantGradeSettings.BonusLv3Key, MerchantGradeSettings.BonusLv3Default);
                var bonusLv4 = await ReadIntConfigAsync(configs, MerchantGradeSettings.BonusLv4Key, MerchantGradeSettings.BonusLv4Default);

                var tiers = new[]
                {
                    new { rank = (int)MerchantGrade.Ordinary, name = "普通", requiredOnSale = 0, requiredDeals = 0, upBonus = 0, note = "未认证，或已认证但在售不足；无牌级权益" },
                    new { rank = (int)MerchantGrade.Bronze, name = "铜牌", requiredOnSale = onSaleMin, requiredDeals = 0, upBonus = bonusLv2, note = "完成平台认证且在售达标" },
                    new { rank = (int)MerchantGrade.Silver, name = "银牌", requiredOnSale = onSaleMin, requiredDeals = silverDealMin, upBonus = bonusLv3, note = "在铜牌基础上，本有效期有成功撮合" },
                    new { rank = (int)MerchantGrade.Gold, name = "金牌", requiredOnSale = onSaleMin, requiredDeals = goldDealMin, upBonus = bonusLv4, note = "在铜牌基础上，本有效期成功撮合达更高次数" }
                };

                return ApiResponseHelper.Ok(new
                {
                    periodDays,
                    graceDays,
                    onSaleMin,
                    silverDealMin,
                    goldDealMin,
                    tiers
                }, httpContext: httpContext);
            })
            .AllowAnonymous()
            .WithName("GetMerchantGradeRules")
            .WithSummary("商家牌级规则")
            .WithDescription("公开规则页数据源：有效期天数、保级天数、在售门槛、银/金牌成交阈值与四档升档礼（不区分商户）");

            /// <summary>
            /// 商家集体任务板（v2.6.0 M3）：启用任务 + 本周期进度 + 完成态。
            /// 缺省取最佳商家（与福利卡同口径，不要求切换当前商户上下文）；
            /// 改动说明（v2.6.0 商家主页）：merchantId 显式指定时校验请求者为该商家在职成员（防窥探他店任务板），
            /// 商家主页成员区按主页所属商家查询
            /// </summary>
            group.MapGet("/merchant-tasks", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMerchantGradeService grades,
                [FromServices] IMerchantTaskService taskService,
                [FromServices] IMerchantTaskRepository taskRepository,
                [FromServices] IMerchantMemberRepository memberRepository,
                [FromServices] OpenFindBearings.Domain.Repositories.IMerchantRepository merchantRepository,
                HttpContext httpContext,
                [FromQuery] Guid? merchantId = null) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                Guid targetId;
                string targetName;
                if (merchantId.HasValue)
                {
                    var membership = await memberRepository.GetActiveByUserAndMerchantAsync(
                        currentUser.UserId.Value, merchantId.Value, httpContext.RequestAborted);
                    if (membership == null)
                        return ApiResponseHelper.Forbidden("仅该商家在职成员可查看其任务板", httpContext);
                    var merchant = await merchantRepository.GetByIdAsync(merchantId.Value, httpContext.RequestAborted);
                    if (merchant == null)
                        return ApiResponseHelper.NotFound("商家不存在", httpContext);
                    targetId = merchant.Id;
                    targetName = merchant.Name;
                }
                else
                {
                    var best = await grades.GetBestForUserAsync(currentUser.UserId.Value, httpContext.RequestAborted);
                    if (best == null)
                        return ApiResponseHelper.Ok(new { merchantId = (Guid?)null, merchantName = (string?)null, tasks = Array.Empty<object>(), completedTotal = 0 }, httpContext: httpContext);
                    targetId = best.MerchantId;
                    targetName = best.MerchantName;
                }

                var tasks = await taskService.GetTasksForMerchantAsync(targetId, httpContext.RequestAborted);
                // 累计完成次数（raid 团本通关数，展示商家集体成就感）
                var completedTotal = await taskRepository.CountCompletionsAsync(targetId, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new
                {
                    merchantId = targetId,
                    merchantName = targetName,
                    tasks = tasks.Select(t => new
                    {
                        taskKey = t.TaskKey,
                        name = t.Name,
                        description = t.Description,
                        target = t.Target,
                        current = t.Current,
                        period = t.Period,
                        rewardType = t.RewardType,
                        rewardAmount = t.RewardAmount,
                        done = t.Done
                    }),
                    completedTotal
                }, httpContext: httpContext);
            })
            .WithName("GetMerchantTasks")
            .WithSummary("商家集体任务板")
            .WithDescription("最佳商家的周期任务进度与完成态（散人为空清单）");

            /// <summary>
            /// 商家实力月榜（v2.6.0 M3）：本月金库入账 TOP 榜 + "我的商家"单独回显。
            /// 只展示商家名/等级/入账额（B2B 供给侧数据，无个人信息隐私负担）；
            /// 改动说明（v2.6.0 任务中心拆分）：merchantId 显式指定时"我的商家"=该店（商家管理页视角，
            /// 校验在职成员），缺省走最佳商户口径（个人任务中心视角）
            /// </summary>
            group.MapGet("/merchant-ranking", async (
                [FromServices] ICurrentUserService currentUser,
                [FromServices] IMerchantGradeService grades,
                [FromServices] IMerchantTaskService taskService,
                [FromServices] IMerchantMemberRepository memberRepository,
                HttpContext httpContext,
                [FromQuery] Guid? merchantId = null) =>
            {
                if (!currentUser.UserId.HasValue)
                    return ApiResponseHelper.Unauthorized(httpContext: httpContext);

                Guid? mineId;
                if (merchantId.HasValue)
                {
                    var membership = await memberRepository.GetActiveByUserAndMerchantAsync(
                        currentUser.UserId.Value, merchantId.Value, httpContext.RequestAborted);
                    if (membership == null)
                        return ApiResponseHelper.Forbidden("仅该商家在职成员可查看其榜单视角", httpContext);
                    mineId = merchantId.Value;
                }
                else
                {
                    var best = await grades.GetBestForUserAsync(currentUser.UserId.Value, httpContext.RequestAborted);
                    mineId = best?.MerchantId;
                }
                var result = await taskService.GetMonthlyRankingAsync(mineId, httpContext.RequestAborted);
                return ApiResponseHelper.Ok(new
                {
                    periodKey = result.PeriodKey,
                    top = result.Top.Select(r => new
                    {
                        rank = r.Rank,
                        merchantId = r.MerchantId,
                        merchantName = r.MerchantName,
                        gradeDisplay = r.GradeDisplay,
                        total = r.Total
                    }),
                    mine = result.Mine == null ? null : new
                    {
                        rank = result.Mine.Rank,
                        merchantId = result.Mine.MerchantId,
                        merchantName = result.Mine.MerchantName,
                        gradeDisplay = result.Mine.GradeDisplay,
                        total = result.Mine.Total
                    }
                }, httpContext: httpContext);
            })
            .WithName("GetMerchantRanking")
            .WithSummary("商家实力月榜")
            .WithDescription("本月金库入账 TOP 榜 + 我的商家回显（rank=0 为未上榜）");

            // ============ Admin 端（规则配置） ============
            var adminGroup = app.MapGroup("/api/admin/points").RequireAuthorization();

            /// <summary>
            /// 积分规则列表（Admin 积分任务管理页数据源）
            /// </summary>
            adminGroup.MapGet("/rules", async (
                [FromServices] IPointGrantRuleRepository ruleRepository,
                HttpContext httpContext) =>
            {
                var rules = await ruleRepository.GetAllAsync();
                return ApiResponseHelper.Ok(rules.Select(r => new
                {
                    id = r.Id,
                    grantType = r.GrantType,
                    displayName = r.DisplayName,
                    amount = r.Amount,
                    dailyLimit = r.DailyLimit,
                    ladderJson = r.LadderJson,
                    isEnabled = r.IsEnabled,
                    description = r.Description
                }).ToList(), httpContext: httpContext);
            })
            .WithName("GetPointRules")
            .WithSummary("积分规则列表")
            .WithDescription("全部赚分规则（分值/每日上限/阶梯/开关）")
            .RequirePermission("points.manage");

            /// <summary>
            /// 更新积分规则（分值/上限/阶梯/开关，改完实时生效）
            /// </summary>
            adminGroup.MapPut("/rules/{id:guid}", async (
                Guid id,
                [FromBody] UpdatePointRuleRequest request,
                [FromServices] IPointGrantRuleRepository ruleRepository,
                [FromServices] OpenFindBearings.Application.Shared.Interfaces.IUnitOfWork unitOfWork,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var rules = await ruleRepository.GetAllAsync(cancellationToken);
                var rule = rules.FirstOrDefault(r => r.Id == id);
                if (rule == null)
                    return ApiResponseHelper.NotFound("规则不存在", httpContext);

                if (request.Amount.HasValue) rule.ChangeAmount(request.Amount.Value);
                if (request.DailyLimit.HasValue) rule.ChangeDailyLimit(request.DailyLimit.Value);
                // 改动说明：空串=清除阶梯（Admin 表单留空提交 ""，与 null"不修改"区分）
                if (request.LadderJson != null) rule.ChangeLadder(string.IsNullOrWhiteSpace(request.LadderJson) ? null : request.LadderJson);
                if (request.IsEnabled.HasValue) rule.SetEnabled(request.IsEnabled.Value);
                await ruleRepository.UpdateAsync(rule, cancellationToken);
                // 端点直调仓储不经 MediatR 管道，需显式提交（与 PointsService 同款）
                await unitOfWork.SaveChangesAsync(cancellationToken);

                return ApiResponseHelper.Ok("规则已更新", httpContext);
            })
            .WithName("UpdatePointRule")
            .WithSummary("更新积分规则")
            .WithDescription("调整分值/每日上限/阶梯/启停，实时生效")
            .RequirePermission("points.manage");

            /// <summary>
            /// 段位档位表列表（v2.12.0 等级玩法，Admin "等级段位"tab 数据源）：全部档位含停用项
            /// </summary>
            adminGroup.MapGet("/levels", async (
                [FromServices] IPointLevelRepository levelRepository,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var levels = await levelRepository.GetAllAsync(cancellationToken);
                return ApiResponseHelper.Ok(levels.Select(l => new
                {
                    id = l.Id,
                    level = l.Level,
                    minTotalEarned = l.MinTotalEarned,
                    name = l.Name,
                    levelUpBonus = l.LevelUpBonus,
                    enabled = l.Enabled
                }).ToList(), httpContext: httpContext);
            })
            .WithName("GetPointLevels")
            .WithSummary("段位档位列表")
            .WithDescription("全部段位档位（阈值/名称/升档礼/启停）")
            .RequirePermission("points.manage");

            /// <summary>
            /// 编辑段位档位（阈值/名称/升档礼/启停，改完实时生效；Level 号不可改——落档与幂等键锚定它）
            /// </summary>
            adminGroup.MapPut("/levels/{id:guid}", async (
                Guid id,
                [FromBody] UpdatePointLevelRequest request,
                [FromServices] IPointLevelRepository levelRepository,
                [FromServices] OpenFindBearings.Application.Shared.Interfaces.IUnitOfWork unitOfWork,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var levels = await levelRepository.GetAllAsync(cancellationToken);
                var level = levels.FirstOrDefault(l => l.Id == id);
                if (level == null)
                    return ApiResponseHelper.NotFound("档位不存在", httpContext);
                if (request.MinTotalEarned < 0 || request.LevelUpBonus < 0)
                    return ApiResponseHelper.BadRequest("阈值与升档礼不能为负", httpContext: httpContext);
                if (string.IsNullOrWhiteSpace(request.Name))
                    return ApiResponseHelper.BadRequest("段位名必填", httpContext: httpContext);
                if (request.Name.Trim().Length > 32)
                    return ApiResponseHelper.BadRequest("段位名不超过 32 字符", httpContext: httpContext);

                level.Update(request.MinTotalEarned, request.Name.Trim(), request.Enabled, request.LevelUpBonus);
                await levelRepository.UpdateAsync(level, cancellationToken);
                // 端点直调仓储不经 MediatR 管道，需显式提交（与规则 PUT 同款）
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return ApiResponseHelper.Ok("档位已更新", httpContext);
            })
            .WithName("UpdatePointLevel")
            .WithSummary("更新段位档位")
            .WithDescription("调整阈值/段位名/升档礼/启停，实时生效")
            .RequirePermission("points.manage");

            // ============ Admin 端（v2.6.0 商家集体任务定义） ============

            /// <summary>
            /// 集体任务定义列表（Admin 管理页数据源，含停用项）
            /// </summary>
            adminGroup.MapGet("/merchant-tasks", async (
                [FromServices] IMerchantTaskRepository taskRepository,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var defs = await taskRepository.GetAllAsync(cancellationToken);
                return ApiResponseHelper.Ok(defs.Select(d => new
                {
                    id = d.Id,
                    taskKey = d.TaskKey,
                    name = d.Name,
                    description = d.Description,
                    metricKey = d.MetricKey,
                    targetValue = d.TargetValue,
                    period = d.Period,
                    rewardType = d.RewardType,
                    rewardAmount = d.RewardAmount,
                    enabled = d.Enabled,
                    sortOrder = d.SortOrder
                }).ToList(), httpContext: httpContext);
            })
            .WithName("GetMerchantTaskDefinitions")
            .WithSummary("商家集体任务列表")
            .WithDescription("全部任务定义（指标/目标/周期/奖励/开关）")
            .RequirePermission("points.manage");

            /// <summary>
            /// 新建集体任务定义（TaskKey 全局唯一——台账与奖励 bizId 锚定它，创建后不可改）
            /// </summary>
            adminGroup.MapPost("/merchant-tasks", async (
                [FromBody] CreateMerchantTaskRequest request,
                [FromServices] IMerchantTaskRepository taskRepository,
                [FromServices] OpenFindBearings.Application.Shared.Interfaces.IUnitOfWork unitOfWork,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var error = ValidateMerchantTaskRequest(request.TaskKey, request.Name, request.Description,
                    request.MetricKey, request.TargetValue, request.Period, request.RewardType, request.RewardAmount);
                if (error != null)
                    return ApiResponseHelper.BadRequest(error, httpContext: httpContext);
                var defs = await taskRepository.GetAllAsync(cancellationToken);
                if (defs.Any(d => string.Equals(d.TaskKey, request.TaskKey.Trim(), StringComparison.Ordinal)))
                    return ApiResponseHelper.BadRequest("任务键已存在", httpContext: httpContext);

                var definition = MerchantTaskDefinition.Create(request.TaskKey.Trim(), request.Name.Trim(),
                    request.Description?.Trim() ?? "", request.MetricKey, request.TargetValue,
                    request.Period, request.RewardType, request.RewardAmount, request.SortOrder);
                await taskRepository.AddDefinitionAsync(definition, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return ApiResponseHelper.Ok(new { id = definition.Id }, "任务已创建", httpContext: httpContext);
            })
            .WithName("CreateMerchantTaskDefinition")
            .WithSummary("新建商家集体任务")
            .WithDescription("创建周期任务定义（TaskKey 不可变）")
            .RequirePermission("points.manage");

            /// <summary>
            /// 编辑集体任务定义（TaskKey 不可变，数值与开关改完实时生效）
            /// </summary>
            adminGroup.MapPut("/merchant-tasks/{id:guid}", async (
                Guid id,
                [FromBody] UpdateMerchantTaskRequest request,
                [FromServices] IMerchantTaskRepository taskRepository,
                [FromServices] OpenFindBearings.Application.Shared.Interfaces.IUnitOfWork unitOfWork,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var definition = await taskRepository.GetByIdAsync(id, cancellationToken);
                if (definition == null)
                    return ApiResponseHelper.NotFound("任务不存在", httpContext);
                var error = ValidateMerchantTaskRequest(definition.TaskKey, request.Name, request.Description,
                    request.MetricKey, request.TargetValue, request.Period, request.RewardType, request.RewardAmount);
                if (error != null)
                    return ApiResponseHelper.BadRequest(error, httpContext: httpContext);

                definition.Update(request.Name.Trim(), request.Description?.Trim() ?? "", request.MetricKey,
                    request.TargetValue, request.Period, request.RewardType, request.RewardAmount,
                    request.Enabled, request.SortOrder);
                await taskRepository.UpdateDefinitionAsync(definition, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return ApiResponseHelper.Ok("任务已更新", httpContext);
            })
            .WithName("UpdateMerchantTaskDefinition")
            .WithSummary("更新商家集体任务")
            .WithDescription("调整目标/周期/奖励/启停，实时生效")
            .RequirePermission("points.manage");

            // ============ 公开端（无需认证） ============

            /// <summary>
            /// 轴承币与商家金规则数据源（v2.17.0 规则数据源）：Taro 规则页渲染用，
            /// 聚合轴承币/商家金各项数值（分值/阶梯/上限/汇率/升档礼），匿名可访问——
            /// 规则页对未登录用户亦展示，数值随运营改配置实时跟随，消除前端硬编码漂移
            /// </summary>
            app.MapGet("/api/points/rules", async (
                [FromServices] IMediator mediator,
                HttpContext httpContext) =>
            {
                var query = new GetPointRulesQuery();
                var result = await mediator.Send(query);
                return ApiResponseHelper.Ok(result, httpContext: httpContext);
            })
            .WithName("GetPublicPointRules")
            .WithSummary("轴承币与商家金规则数据源")
            .WithDescription("规则页数据源：轴承币/商家金各项数值，匿名可访问")
            .AllowAnonymous();
        }

        /// <summary>
        /// 读 Business.* 整型配置（缺失/非法/负数回退默认）——与 MerchantGradeService/MerchantPointsService
        /// 同口径；v2.13.0 商家等级详情端点透出阈值与升档礼金额用
        /// </summary>
        private static async Task<int> ReadIntConfigAsync(ISystemConfigRepository configs, string key, int fallback)
        {
            var parsed = await configs.GetValueAsync<int?>(key, null);
            return parsed.HasValue && parsed.Value >= 0 ? parsed.Value : fallback;
        }

        /// <summary>
        /// 任务定义请求公共校验（键/名必填、指标与周期与奖励枚举合法、数值为正）；通过返回 null
        /// </summary>
        private static string? ValidateMerchantTaskRequest(string? taskKey, string? name, string? description,
            string? metricKey, int targetValue, int period, int rewardType, int rewardAmount)
        {
            if (string.IsNullOrWhiteSpace(taskKey) || taskKey.Trim().Length > 64)
                return "任务键必填且不超过 64 字符";
            if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 64)
                return "任务名必填且不超过 64 字符";
            if (description != null && description.Length > 256)
                return "描述不超过 256 字符";
            if (metricKey is not (MerchantTaskDefinition.MetricCorrections or MerchantTaskDefinition.MetricTreasury
                or MerchantTaskDefinition.MetricProducts))
                return "指标仅支持 corrections/treasury/products";
            if (period is not (MerchantTaskDefinition.PeriodWeekly or MerchantTaskDefinition.PeriodMonthly))
                return "周期仅支持 1 周 / 2 月";
            if (rewardType is not (MerchantTaskDefinition.RewardMembers or MerchantTaskDefinition.RewardTreasury))
                return "奖励对象仅支持 1 成员 / 2 金库";
            if (targetValue <= 0 || rewardAmount <= 0)
                return "目标值与奖励分值须为正";
            return null;
        }
    }

    /// <summary>集体任务新建请求（TaskKey 创建后不可变）</summary>
    public record CreateMerchantTaskRequest(string TaskKey, string Name, string? Description,
        string MetricKey, int TargetValue, int Period, int RewardType, int RewardAmount, int SortOrder);

    /// <summary>集体任务编辑请求（TaskKey 不在字段内——锚定台账不可改）</summary>
    public record UpdateMerchantTaskRequest(string Name, string? Description,
        string MetricKey, int TargetValue, int Period, int RewardType, int RewardAmount, bool Enabled, int SortOrder);

    /// <summary>
    /// 积分规则更新请求（字段可空=不修改）
    /// </summary>
    /// <param name="Amount">基础分值</param>
    /// <param name="DailyLimit">每日上限（0=不限）</param>
    /// <param name="LadderJson">连续阶梯 JSON 数组</param>
    /// <param name="IsEnabled">启用开关</param>
    public record UpdatePointRuleRequest(int? Amount, int? DailyLimit, string? LadderJson, bool? IsEnabled);

    /// <summary>
    /// 段位档位更新请求（v2.12.0 等级玩法；Level 号不在字段内——落档与升档礼幂等键锚定它不可改）
    /// </summary>
    /// <param name="MinTotalEarned">进入该档最低累计获得轴承币</param>
    /// <param name="Name">段位名</param>
    /// <param name="LevelUpBonus">升档礼轴承币（0=不发）</param>
    /// <param name="Enabled">启用开关</param>
    public record UpdatePointLevelRequest(int MinTotalEarned, string Name, int LevelUpBonus, bool Enabled);

    internal static class PointTaskHelper
    {
        /// <summary>
        /// 解析阶梯 JSON 数组（非法/空返回 null，任务中心据此展示"最高 X 分"）
        /// </summary>
        /// <param name="ladderJson">阶梯 JSON 字符串</param>
        public static List<int>? ParseLadder(string? ladderJson)
        {
            if (string.IsNullOrWhiteSpace(ladderJson))
                return null;
            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<List<int>>(ladderJson);
            }
            catch (System.Text.Json.JsonException)
            {
                return null;
            }
        }
    }
}
