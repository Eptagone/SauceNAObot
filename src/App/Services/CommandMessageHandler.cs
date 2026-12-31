// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Text.RegularExpressions;
using SauceNAO.Core.Exceptions;
using SauceNAO.Core.Services;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Extensions.Commands;

namespace SauceNAO.App.Services;

/// <summary>
/// Handles bot commands in messages
/// </summary>
[Priority(1)]
partial class CommandMessageHandler(
    IBotInfoProvider botInfo,
    CommandRegistry commandRegistry,
    IServiceProvider serviceProvider
) : IMessageHandler
{
    [GeneratedRegex(@"""(?<arg>[^""]+)""|(?<arg>\S+)", RegexOptions.Compiled)]
    private static partial Regex GetArgPattern();

    public async Task<bool> TryHandleAsync(Message message, CancellationToken cancellationToken)
    {
        if (BotCommandParser.TryParse(message, out var result))
        {
            var (commandName, commandArgs, username) = result;
            var botUsername = await botInfo.GetUsernameAsync(cancellationToken);

            // Only handle commands for the current bot
            if (string.IsNullOrEmpty(username) || username == botUsername)
            {
                if (commandRegistry.TryGetCommandType(commandName, out var commandType))
                {
                    var command = (ICommandHandler)serviceProvider.GetRequiredService(commandType);
                    IEnumerable<string> args = string.IsNullOrEmpty(commandArgs)
                        ? []
                        : GetArgPattern()
                            .Matches(commandArgs)
                            .Select(match => match.Groups["arg"].Value);

                    try
                    {
                        await command.InvokeAsync(message, [.. args], cancellationToken);
                    }
                    catch (DownloadFailedException exp)
                    {
                        throw new CommandException(commandName, message, exp)
                        {
                            SentMessage = exp.SentMessage,
                        };
                    }
                    catch (UnknownMessageException exp)
                    {
                        throw new CommandException(commandName, message, exp.InnerException)
                        {
                            SentMessage = exp.SentMessage,
                        };
                    }
                    catch (MessageException)
                    {
                        throw;
                    }
                    catch (Exception exp)
                    {
                        throw new CommandException(commandName, message, exp);
                    }
                }
            }

            return true;
        }

        return false;
    }
}
