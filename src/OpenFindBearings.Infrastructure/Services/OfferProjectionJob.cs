using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OpenFindBearings.Infrastructure.Services
{
    /// <summary>
    /// 货架投影每日重建任务（v3.0.0）：业务日 04:00 全量重建 Offers，兜底增量同步遗漏。
    /// 增量同步由审核/上下架/改价路径负责，本任务只保证最终一致。
    /// </summary>
    public class OfferProjectionJob : BackgroundService
    {
        /// <summary>检查间隔：半小时一次，只对齐业务日 04:00</summary>
        private static readonly TimeSpan TickInterval = TimeSpan.FromMinutes(30);

        /// <summary>重建触发时刻（业务日小时）</summary>
        private const int RebuildHour = 4;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<OfferProjectionJob> _logger;

        /// <summary>最近一次已执行重建的业务日期（yyyy-MM-dd），防止同日重复</summary>
        private string? _lastRunDate;

        /// <summary>构造：注入作用域工厂与日志</summary>
        public OfferProjectionJob(IServiceScopeFactory scopeFactory, ILogger<OfferProjectionJob> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        /// <summary>后台循环：每小时对业务日 04:00 执行一次全量重建</summary>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // v3.0.0 启动自检：货架为空（首次部署或迁移后）立即重建一次，避免商城空白
            try
            {
                using var bootScope = _scopeFactory.CreateScope();
                var projection = bootScope.ServiceProvider.GetRequiredService<OfferProjectionService>();
                var offers = bootScope.ServiceProvider.GetRequiredService<OpenFindBearings.Domain.Repositories.IOfferRepository>();
                var (_, total) = await offers.GetPagedAsync(null, null, null, 1, 1, stoppingToken);
                if (total == 0)
                {
                    await projection.RebuildAllAsync(stoppingToken);
                    _logger.LogInformation("货架为空，启动时已完成首次投影重建");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "货架投影启动自检失败");
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var nowLocal = OpenFindBearings.Domain.Services.BusinessClock.Now;
                    var todayKey = nowLocal.ToString("yyyy-MM-dd");
                    if (nowLocal.Hour == RebuildHour && _lastRunDate != todayKey)
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var projection = scope.ServiceProvider.GetRequiredService<OfferProjectionService>();
                        var count = await projection.RebuildAllAsync(stoppingToken);
                        _lastRunDate = todayKey;
                        _logger.LogInformation("货架投影每日重建完成，共 {Count} 条", count);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "货架投影每日重建失败");
                }

                // 增量对账（v3.0.0）：过期置顶降级 + 来源变更补偿，覆盖不经过商城写端点的写入路径
                try
                {
                    using var reconcileScope = _scopeFactory.CreateScope();
                    var projection = reconcileScope.ServiceProvider.GetRequiredService<OfferProjectionService>();
                    await projection.ReconcileAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "货架投影增量对账失败");
                }

                await Task.Delay(TickInterval, stoppingToken);
            }
        }
    }
}