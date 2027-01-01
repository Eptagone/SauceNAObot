// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Core.Services;

/// <summary>
/// Checks whether an image search in a group targets media sent by a blocked game bot.
/// </summary>
public interface IAnticheatService
{
    /// <summary>
    /// Checks if <paramref name="mediaMessage"/> originates from a bot registered in the
    /// group's anti-cheat list. If blocked, sends a localized warning reply to
    /// <paramref name="requestMessage"/> and returns <see langword="true"/>.
    /// </summary>
    Task<bool> TryBlockAsync(
        Message requestMessage,
        Message mediaMessage,
        CancellationToken cancellationToken = default
    );
}
