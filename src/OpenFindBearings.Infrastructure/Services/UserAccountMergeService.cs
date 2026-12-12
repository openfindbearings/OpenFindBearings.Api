using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpenFindBearings.Application.Services;
using OpenFindBearings.Domain.Entities;
using OpenFindBearings.Infrastructure.Persistence.Data;

namespace OpenFindBearings.Infrastructure.Services
{
    /// <summary>
    /// 账号合并服务实现：把第三方空号在业务库的个人数据迁移到手机号账号。
    /// 只处理低价值个人数据（收藏、关注、浏览历史、通知、偏好）；
    /// 冲突项统一「保留目标、删除来源」，不覆盖目标已有记录。
    /// 实体只改跟踪状态，不做 SaveChanges，由命令管道的 UnitOfWork 统一提交。
    /// </summary>
    public class UserAccountMergeService : IUserAccountMergeService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<UserAccountMergeService> _logger;

        /// <summary>注入数据库上下文与日志</summary>
        public UserAccountMergeService(ApplicationDbContext context, ILogger<UserAccountMergeService> logger)
        {
            _context = context;
            _logger = logger;
        }

        /// <summary>执行六张个人数据表的归属迁移，返回迁移的记录数</summary>
        public async Task<int> MergeAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken = default)
        {
            if (fromUserId == toUserId)
            {
                return 0;
            }

            var moved = 0;

            moved += await MergeFavoritesAsync(fromUserId, toUserId, cancellationToken);
            moved += await MergeFollowsAsync(fromUserId, toUserId, cancellationToken);
            moved += await MergeBearingHistoryAsync(fromUserId, toUserId, cancellationToken);
            moved += await MergeMerchantHistoryAsync(fromUserId, toUserId, cancellationToken);
            moved += await MoveNotificationsAsync(fromUserId, toUserId, cancellationToken);
            moved += await MergePreferenceAsync(fromUserId, toUserId, cancellationToken);

            _logger.LogInformation("账号数据迁移完成: From={FromUserId}, To={ToUserId}, Moved={Moved}",
                fromUserId, toUserId, moved);
            return moved;
        }

        /// <summary>迁移轴承收藏，目标已收藏同一轴承时删除来源记录</summary>
        private async Task<int> MergeFavoritesAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetBearingIds = await _context.UserFavorites.AsNoTracking()
                .Where(x => x.UserId == toUserId)
                .Select(x => x.BearingId)
                .ToListAsync(cancellationToken);
            var targetSet = targetBearingIds.ToHashSet();

            var sourceItems = await _context.UserFavorites
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            var moved = 0;
            foreach (var item in sourceItems)
            {
                if (targetSet.Contains(item.BearingId))
                {
                    RemoveEntity(item);
                }
                else
                {
                    SetUserId(item, toUserId);
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>迁移商家关注，目标已关注同一商家时删除来源记录</summary>
        private async Task<int> MergeFollowsAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetMerchantIds = await _context.UserFollows.AsNoTracking()
                .Where(x => x.UserId == toUserId)
                .Select(x => x.MerchantId)
                .ToListAsync(cancellationToken);
            var targetSet = targetMerchantIds.ToHashSet();

            var sourceItems = await _context.UserFollows
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            var moved = 0;
            foreach (var item in sourceItems)
            {
                if (targetSet.Contains(item.MerchantId))
                {
                    RemoveEntity(item);
                }
                else
                {
                    SetUserId(item, toUserId);
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>迁移轴承浏览历史，目标已浏览同一轴承时删除来源记录</summary>
        private async Task<int> MergeBearingHistoryAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetBearingIds = await _context.UserBearingHistories.AsNoTracking()
                .Where(x => x.UserId == toUserId)
                .Select(x => x.BearingId)
                .ToListAsync(cancellationToken);
            var targetSet = targetBearingIds.ToHashSet();

            var sourceItems = await _context.UserBearingHistories
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            var moved = 0;
            foreach (var item in sourceItems)
            {
                if (targetSet.Contains(item.BearingId))
                {
                    RemoveEntity(item);
                }
                else
                {
                    SetUserId(item, toUserId);
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>迁移商家浏览历史，目标已浏览同一商家时删除来源记录</summary>
        private async Task<int> MergeMerchantHistoryAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetMerchantIds = await _context.UserMerchantHistories.AsNoTracking()
                .Where(x => x.UserId == toUserId)
                .Select(x => x.MerchantId)
                .ToListAsync(cancellationToken);
            var targetSet = targetMerchantIds.ToHashSet();

            var sourceItems = await _context.UserMerchantHistories
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            var moved = 0;
            foreach (var item in sourceItems)
            {
                if (targetSet.Contains(item.MerchantId))
                {
                    RemoveEntity(item);
                }
                else
                {
                    SetUserId(item, toUserId);
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>站内通知整体改归属，属于用户可继续查看的历史消息</summary>
        private async Task<int> MoveNotificationsAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var items = await _context.Notifications
                .Where(x => x.UserId == fromUserId)
                .ToListAsync(cancellationToken);

            foreach (var item in items)
            {
                SetUserId(item, toUserId);
            }
            return items.Count;
        }

        /// <summary>用户偏好：目标已有则丢弃来源，否则整体改归属</summary>
        private async Task<int> MergePreferenceAsync(Guid fromUserId, Guid toUserId, CancellationToken cancellationToken)
        {
            var targetExists = await _context.UserPreferences.AsNoTracking()
                .AnyAsync(x => x.UserId == toUserId, cancellationToken);
            var source = await _context.UserPreferences
                .FirstOrDefaultAsync(x => x.UserId == fromUserId, cancellationToken);

            if (source == null)
            {
                return 0;
            }

            if (targetExists)
            {
                RemoveEntity(source);
                return 0;
            }

            SetUserId(source, toUserId);
            return 1;
        }

        /// <summary>
        /// 修改实体的 UserId 映射属性。
        /// 实体上的 UserId 为私有 setter，通过 EF 的属性入口赋值，不破坏领域封装。
        /// </summary>
        private void SetUserId(object entity, Guid userId)
        {
            var entry = _context.Entry(entity);
            if (entry.State == EntityState.Detached)
            {
                _context.Attach(entity);
                entry = _context.Entry(entity);
            }
            entry.Property(nameof(UserBearingFavorite.UserId)).CurrentValue = userId;
            entry.Property(nameof(UserBearingFavorite.UserId)).IsModified = true;
        }

        /// <summary>删除来源记录，离线实体先挂载再删除</summary>
        private void RemoveEntity(object entity)
        {
            var entry = _context.Entry(entity);
            if (entry.State == EntityState.Detached)
            {
                _context.Attach(entity);
            }
            _context.Remove(entity);
        }
    }
}