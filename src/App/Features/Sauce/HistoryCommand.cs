// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.App.Resources;
using SauceNAO.Core.Data;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Extensions;
using Telegram.BotAPI.Extensions.Commands;

namespace SauceNAO.App.Features.Sauce;

[BotCommand("history", "Manage your found sauces", ["historial"])]
[BotCommandVisibility(BotCommandVisibility.PrivateChats)]
[LocalizedBotCommand("es", "historial", "Administrar tus salsas encontradas")]
class HistoryCommand(
    IContextProvider contextProvider,
    ISearchHistoryRepository historyRepository,
    IBetterStringLocalizer<HistoryCommand> localizer,
    ITelegramBotClient client
) : ICommandHandler
{
    public async Task InvokeAsync(
        Message message,
        string[] args,
        CancellationToken cancellationToken
    )
    {
        if (message.Chat.Type == ChatTypes.Private)
        {
            await contextProvider.LoadAsync(message, cancellationToken);

            var action = args.FirstOrDefault()?.ToLowerInvariant();
            switch (action)
            {
                case "clear":
                case "clean":
                case "limpiar":
                case "borrar":
                case "vaciar":
                    await client.SendChatActionAsync(
                        message.Chat.Id,
                        ChatActions.Typing,
                        cancellationToken: cancellationToken
                    );
                    await historyRepository.ClearUserHistoryAsync(
                        message.From!.Id,
                        cancellationToken
                    );

                    await client.SendMessageAsync(
                        localizer["HistoryCleared"],
                        chatId: message.Chat.Id,
                        replyParameters: new()
                        {
                            AllowSendingWithoutReply = true,
                            MessageId = message.MessageId,
                        },
                        cancellationToken: cancellationToken
                    );
                    break;

                default:
                    var initialQuery = args.Length > 0 ? string.Join(' ', args) : string.Empty;
                    await client.SendMessageAsync(
                        localizer["HistoryHelp"],
                        chatId: message.Chat.Id,
                        parseMode: FormatStyles.HTML,
                        replyParameters: new ReplyParameters
                        {
                            MessageId = message.MessageId,
                            AllowSendingWithoutReply = true,
                        },
                        replyMarkup: new InlineKeyboardMarkup(
                            new InlineKeyboardBuilder().AppendSwitchInlineQueryCurrentChat(
                                localizer["HistoryHelpButton"],
                                initialQuery
                            )
                        ),
                        cancellationToken: cancellationToken
                    );
                    break;
            }
        }
    }
}
