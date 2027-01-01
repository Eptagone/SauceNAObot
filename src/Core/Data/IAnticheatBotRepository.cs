// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.Core.Entities;

namespace SauceNAO.Core.Data;

/// <summary>
/// Manages bots registered for anti-cheat protection in Telegram groups.
/// </summary>
public interface IAnticheatBotRepository : IRepository<AnticheatBot>
{
    /// <summary>
    /// Retrieves all anti-cheat bots registered for the specified group.
    /// </summary>
    Task<IReadOnlyList<AnticheatBot>> GetByGroupIdAsync(
        int groupId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Finds an anti-cheat bot registered for the specified group by Telegram user ID or username.
    /// </summary>
    Task<AnticheatBot?> FindAsync(
        int groupId,
        long? botUserId,
        string? botUsername,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Removes all anti-cheat bots registered for the specified group.
    /// </summary>
    Task<int> ClearGroupAsync(int groupId, CancellationToken cancellationToken = default);
}
