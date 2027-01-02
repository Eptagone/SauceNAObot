// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.Core.Models;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Core.Services;

/// <summary>
/// Handles the sauce search
/// </summary>
public interface ISauceHandler
{
    /// <summary>
    /// Perform the sauce search to the given message
    /// </summary>
    /// <param name="target">The target media</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation</param>
    /// <returns></returns>
    Task HandleAsync(MediaTarget target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Perform the sauce search to the given message
    /// </summary>
    /// <param name="target">The target media</param>
    /// <param name="similarity">The similarity threshold</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation</param>
    /// <returns></returns>
    Task HandleAsync(
        MediaTarget target,
        float similarity,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Perform the sauce search using a direct public image URL.
    /// </summary>
    /// <param name="message">The command message</param>
    /// <param name="imageUrl">A validated public HTTP(S) image URL</param>
    /// <param name="similarity">The similarity threshold</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation</param>
    Task HandleUrlAsync(
        Message message,
        string imageUrl,
        float similarity = 55,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Build the sauce info and keyboard for the given sauces
    /// </summary>
    /// <param name="sauces">List of sauces</param>
    /// <param name="maxLength">Maximum character length of the formatted text (4096 for messages, 1024 for media captions)</param>
    /// <returns></returns>
    ValueTuple<string, InlineKeyboardMarkup> CookSauces(
        IEnumerable<Sauce> sauces,
        int maxLength = 4096
    );
}
