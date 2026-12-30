// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.App.Resources;
using SauceNAO.Core.Exceptions;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;
using Telegram.BotAPI.UpdatingMessages;

namespace SauceNAO.App.Exceptions;

sealed class CommandExceptionHandler(
    IContextProvider contextProvider,
    ILogger<CommandExceptionHandler> logger,
    IBetterStringLocalizer<CommandExceptionHandler> localizer,
    ITelegramBotClient client
) : IMessageExceptionHandler
{
    public async Task<bool> TryHandleAsync(
        MessageException exception,
        CancellationToken cancellationToken
    )
    {
        if (exception is CommandException ce)
        {
            await this.HandleAsync(ce, cancellationToken);
            return true;
        }

        return false;
    }

    private async Task HandleAsync(CommandException exception, CancellationToken cancellationToken)
    {
        logger.LogFailedToProcessCommand(exception.CommandName, exception.InnerException);
        await contextProvider.LoadAsync(exception.ReceivedMessage, cancellationToken);

        if (exception.SentMessage is null)
        {
            await client.SendMessageAsync(
                localizer["Message"],
                chatId: exception.ReceivedMessage.Chat.Id,
                cancellationToken: cancellationToken
            );
        }
        else
        {
            await client.EditMessageTextAsync(
                exception.ReceivedMessage.Chat.Id,
                exception.SentMessage.MessageId,
                text: localizer["Message"],
                cancellationToken: cancellationToken
            );
        }
    }
}
