// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;

namespace SauceNAO.Infrastructure.Data.Repositories;

sealed class AnticheatBotRepository(SnaoDbContext context)
    : RepositoryBase<AnticheatBot>(context),
        IAnticheatBotRepository
{
    public async Task<IReadOnlyList<AnticheatBot>> GetByGroupIdAsync(
        int groupId,
        CancellationToken cancellationToken = default
    ) =>
        await context
            .AnticheatBots.AsNoTracking()
            .Where(b => b.GroupId == groupId)
            .OrderBy(b => b.BotUsername)
            .ToListAsync(cancellationToken);

    public Task<AnticheatBot?> FindAsync(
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
            return Task.FromResult<AnticheatBot?>(null);
        }

        return context
            .AnticheatBots.AsNoTracking()
            .FirstOrDefaultAsync(
                b =>
                    b.GroupId == groupId
                    && (
                        (botUserId != null && b.BotUserId == botUserId)
                        || (normalized != null && b.BotUsername == normalized)
                    ),
                cancellationToken
            );
    }

    public Task<int> ClearGroupAsync(int groupId, CancellationToken cancellationToken = default) =>
        context
            .AnticheatBots.Where(b => b.GroupId == groupId)
            .ExecuteDeleteAsync(cancellationToken);
}
