// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using SauceNAO.Core.Entities.Abstractions;

namespace SauceNAO.Core.Entities;

/// <summary>
/// Represents a bot registered for anti-cheat protection in a Telegram group.
/// </summary>
public class AnticheatBot(string botUsername) : TimestampableEntity
{
    /// <summary>
    /// Foreign key to the group where this bot is blocked.
    /// </summary>
    public int GroupId { get; set; }

    /// <summary>
    /// Optional. Immutable Telegram user ID of the bot.
    /// </summary>
    public long? BotUserId { get; set; }

    /// <summary>
    /// Normalized (lowercase, without '@') Telegram username of the bot.
    /// </summary>
    [MaxLength(32)]
    public string BotUsername { get; set; } = botUsername;

    /// <summary>
    /// The group where this bot is registered.
    /// </summary>
    public ChatEntity Group { get; set; } = default!;
}
