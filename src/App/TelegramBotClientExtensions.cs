// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.App;

internal static class TelegramBotClientExtensions
{
    public static Task<Message> ReplyAsync(
        this ITelegramBotClient client,
        Message message,
        string text,
        string? parseMode = null,
        ReplyMarkup? replyMarkup = null,
        bool disableLinkPreview = false,
        int? replyToMessageId = null,
        CancellationToken cancellationToken = default
    ) =>
        client.SendMessageAsync(
            text,
            chatId: message.Chat.Id,
            parseMode: parseMode,
            linkPreviewOptions: disableLinkPreview ? new() { IsDisabled = true } : null,
            replyParameters: new()
            {
                AllowSendingWithoutReply = true,
                MessageId = replyToMessageId ?? message.MessageId,
            },
            replyMarkup: replyMarkup,
            cancellationToken: cancellationToken
        );
}
