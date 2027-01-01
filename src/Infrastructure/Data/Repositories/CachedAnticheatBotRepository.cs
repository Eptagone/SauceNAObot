// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;

namespace SauceNAO.Infrastructure.Data.Repositories;

/// <summary>
/// Caches per-group anti-cheat bot lists in <see cref="IDistributedCache"/> and invalidates on write.
/// </summary>
sealed partial class CachedAnticheatBotRepository(
    IAnticheatBotRepository inner,
    IDistributedCache cache,
    ILogger<CachedAnticheatBotRepository> logger
) : IAnticheatBotRepository
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    private sealed record CachedBot(
        int Id,
        int GroupId,
        long? BotUserId,
        string BotUsername,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt
    );

    public async Task<IReadOnlyList<AnticheatBot>> GetByGroupIdAsync(
        int groupId,
        CancellationToken cancellationToken = default
    )
    {
        var cacheKey = GetCacheKey(groupId);
        try
        {
            var cached = await cache.GetStringAsync(cacheKey, cancellationToken);
            if (cached is not null)
            {
                var items = JsonSerializer.Deserialize<List<CachedBot>>(cached);
                if (items is not null)
                {
                    return items.Select(ToEntity).ToList();
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogCacheReadFailed(logger, groupId, ex);
        }

        var bots = await inner.GetByGroupIdAsync(groupId, cancellationToken);

        try
        {
            var payload = JsonSerializer.Serialize(bots.Select(ToDto));
            await cache.SetStringAsync(
                cacheKey,
                payload,
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = CacheDuration,
                },
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogCacheWriteFailed(logger, groupId, ex);
        }

        return bots;
    }

    public async Task<AnticheatBot?> FindAsync(
        int groupId,
        long? botUserId,
        string? botUsername,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = string.IsNullOrWhiteSpace(botUsername)
            ? null
            : botUsername.Trim().TrimStart('@').ToLowerInvariant();

        if (botUserId is null && normalized is null)
        {
            return null;
        }

        var bots = await this.GetByGroupIdAsync(groupId, cancellationToken);
        return bots.FirstOrDefault(b =>
            (botUserId is not null && b.BotUserId == botUserId)
            || (normalized is not null && b.BotUsername == normalized)
        );
    }

    public async Task<AnticheatBot> InsertAsync(
        AnticheatBot entity,
        CancellationToken cancellationToken = default
    )
    {
        var inserted = await inner.InsertAsync(entity, cancellationToken);
        await this.InvalidateAsync(inserted.GroupId, cancellationToken);
        return inserted;
    }

    public async Task<AnticheatBot> UpdateAsync(
        AnticheatBot entity,
        CancellationToken cancellationToken = default
    )
    {
        var updated = await inner.UpdateAsync(entity, cancellationToken);
        await this.InvalidateAsync(updated.GroupId, cancellationToken);
        return updated;
    }

    public async Task DeleteAsync(
        AnticheatBot entity,
        CancellationToken cancellationToken = default
    )
    {
        await inner.DeleteAsync(entity, cancellationToken);
        await this.InvalidateAsync(entity.GroupId, cancellationToken);
    }

    public async Task<int> ClearGroupAsync(
        int groupId,
        CancellationToken cancellationToken = default
    )
    {
        var removed = await inner.ClearGroupAsync(groupId, cancellationToken);
        await this.InvalidateAsync(groupId, cancellationToken);
        return removed;
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        inner.CountAsync(cancellationToken);

    internal static string GetCacheKey(int groupId) => $"anticheats/group/{groupId}";

    private async Task InvalidateAsync(int groupId, CancellationToken cancellationToken)
    {
        try
        {
            await cache.RemoveAsync(GetCacheKey(groupId), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogCacheInvalidationFailed(logger, groupId, ex);
        }
    }

    private static CachedBot ToDto(AnticheatBot entity) =>
        new(
            entity.Id,
            entity.GroupId,
            entity.BotUserId,
            entity.BotUsername,
            entity.CreatedAt,
            entity.UpdatedAt
        );

    private static AnticheatBot ToEntity(CachedBot dto) =>
        new(dto.BotUsername)
        {
            Id = dto.Id,
            GroupId = dto.GroupId,
            BotUserId = dto.BotUserId,
            CreatedAt = dto.CreatedAt,
            UpdatedAt = dto.UpdatedAt,
        };

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Failed to read cached anti-cheat bots for group {GroupId}; falling back to database."
    )]
    private static partial void LogCacheReadFailed(ILogger logger, int groupId, Exception ex);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Warning,
        Message = "Failed to cache anti-cheat bots for group {GroupId}."
    )]
    private static partial void LogCacheWriteFailed(ILogger logger, int groupId, Exception ex);

    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Warning,
        Message = "Failed to invalidate cached anti-cheat bots for group {GroupId}."
    )]
    private static partial void LogCacheInvalidationFailed(
        ILogger logger,
        int groupId,
        Exception ex
    );
}
