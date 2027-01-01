// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.App.Resources;
using SauceNAO.Core.Data;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.App.Services;

sealed class AnticheatService(
    IContextProvider contextProvider,
    IAnticheatBotRepository repository,
    IBetterStringLocalizer<AnticheatService> localizer,
    ITelegramBotClient client
) : IAnticheatService
{
    public async Task<bool> TryBlockAsync(
        Message requestMessage,
        Message mediaMessage,
        CancellationToken cancellationToken = default
    )
    {
        if (requestMessage.Chat.Type == ChatTypes.Private)
        {
            return false;
        }

        var sourceBot = ExtractSourceBot(mediaMessage);
        if (sourceBot is null)
        {
            return false;
        }

        var (_, group) = await contextProvider.LoadAllAsync(requestMessage, cancellationToken);
        if (group is null)
        {
            return false;
        }

        var blocked = await repository.FindAsync(
            group.Id,
            sourceBot.Id,
            sourceBot.Username,
            cancellationToken
        );
        if (blocked is null)
        {
            return false;
        }

        // Backfill immutable Telegram user ID if originally registered by username only.
        if (blocked.BotUserId is null)
        {
            blocked.BotUserId = sourceBot.Id;
            await repository.UpdateAsync(blocked, cancellationToken);
        }

        await client.SendMessageAsync(
            localizer["NoCheating"],
            chatId: requestMessage.Chat.Id,
            replyParameters: new()
            {
                AllowSendingWithoutReply = true,
                MessageId = requestMessage.MessageId,
            },
            cancellationToken: cancellationToken
        );
        return true;
    }

    internal static User? ExtractSourceBot(Message mediaMessage)
    {
        if (mediaMessage.From is { IsBot: true } fromBot)
        {
            return fromBot;
        }
        if (mediaMessage.ViaBot is { } viaBot)
        {
            return viaBot;
        }
        if (mediaMessage.ForwardOrigin is MessageOriginUser { SenderUser: { IsBot: true } fwdBot })
        {
            return fwdBot;
        }
        return null;
    }
}
