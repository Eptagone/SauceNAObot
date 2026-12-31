// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

namespace SauceNAO.Core.Services;

/// <summary>
/// Provides cached metadata about the running Telegram bot.
/// </summary>
public interface IBotInfoProvider
{
    /// <summary>
    /// Gets the bot's username, fetching and caching it on first access.
    /// </summary>
    Task<string?> GetUsernameAsync(CancellationToken cancellationToken = default);
}
