// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Text.RegularExpressions;
using SauceNAO.App.Resources;
using SauceNAO.App.Services;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Extensions;
using Telegram.BotAPI.Extensions.Commands;

namespace SauceNAO.App.Features.Anticheats;

[
    BotCommand(
        "anticheats",
        "Block image searches from specific game bots in this group",
        ["anticheat"]
    ),
    LocalizedBotCommand("es", "Bloquear búsquedas de imágenes de bots de juegos en este grupo"),
    BotCommandVisibility(BotCommandVisibility.Administrators)
]
sealed partial class AnticheatCommand(
    IContextProvider contextProvider,
    IAnticheatBotRepository repository,
    IBetterStringLocalizer<AnticheatCommand> localizer,
    ITelegramBotClient client
) : ICommandHandler
{
    [GeneratedRegex(@"^[a-zA-Z][a-zA-Z0-9_]{4,31}$", RegexOptions.Compiled)]
    private static partial Regex BotUsernamePattern();

    public async Task InvokeAsync(
        Message message,
        string[] args,
        CancellationToken cancellationToken
    )
    {
        if (message.Chat.Type == ChatTypes.Private)
        {
            return;
        }

        var admins = await client.GetChatAdministratorsAsync(
            message.Chat.Id,
            cancellationToken: cancellationToken
        );
        if (!admins.Any(admin => admin.User.Id == message.From!.Id))
        {
            return;
        }

        await client.SendChatActionAsync(
            message.Chat.Id,
            ChatActions.Typing,
            cancellationToken: cancellationToken
        );

        var (_, group) = await contextProvider.LoadAllAsync(message, cancellationToken);
        if (group is null)
        {
            return;
        }

        var action = args.FirstOrDefault()?.ToLowerInvariant() ?? "help";
        switch (action)
        {
            case "add":
                await this.HandleAddAsync(
                    message,
                    group,
                    args.Skip(1).ToArray(),
                    cancellationToken
                );
                break;

            case "remove":
            case "delete":
                await this.HandleRemoveAsync(
                    message,
                    group,
                    args.Skip(1).ToArray(),
                    cancellationToken
                );
                break;

            case "list":
                await this.HandleListAsync(message, group, cancellationToken);
                break;

            case "clear":
                await repository.ClearGroupAsync(group.Id, cancellationToken);
                await this.ReplyAsync(message, localizer["ListCleared"], cancellationToken);
                break;

            case "help":
            default:
                await this.ReplyAsync(message, localizer["Help"], cancellationToken);
                break;
        }
    }

    private async Task HandleAddAsync(
        Message message,
        ChatEntity group,
        string[] botArgs,
        CancellationToken cancellationToken
    )
    {
        if (botArgs.Length == 0)
        {
            if (message.ReplyToMessage is null)
            {
                await this.ReplyAsync(message, localizer["Help"], cancellationToken);
                return;
            }

            var sourceBot = AnticheatService.ExtractSourceBot(message.ReplyToMessage);
            if (sourceBot is null || string.IsNullOrWhiteSpace(sourceBot.Username))
            {
                await this.ReplyAsync(message, localizer["ReplyNotABot"], cancellationToken);
                return;
            }

            var normalized = NormalizeUsername(sourceBot.Username);
            var existing = await repository.FindAsync(
                group.Id,
                sourceBot.Id,
                normalized,
                cancellationToken
            );
            if (existing is not null)
            {
                if (existing.BotUserId is null)
                {
                    existing.BotUserId = sourceBot.Id;
                    await repository.UpdateAsync(existing, cancellationToken);
                }
                await this.ReplyAsync(
                    message,
                    localizer["BotAlreadyRegistered", FormatMention(normalized)],
                    cancellationToken
                );
                return;
            }

            await repository.InsertAsync(
                new AnticheatBot(normalized) { GroupId = group.Id, BotUserId = sourceBot.Id },
                cancellationToken
            );
            await this.ReplyAsync(
                message,
                localizer["BotAdded", FormatMention(normalized)],
                cancellationToken
            );
            return;
        }

        var added = new List<string>();
        var alreadyRegistered = new List<string>();
        var invalid = new List<string>();

        foreach (var raw in botArgs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var normalized = NormalizeUsername(raw);
            if (!IsValidBotUsername(normalized))
            {
                invalid.Add(raw);
                continue;
            }

            var existing = await repository.FindAsync(
                group.Id,
                null,
                normalized,
                cancellationToken
            );
            if (existing is not null)
            {
                alreadyRegistered.Add(FormatMention(normalized));
                continue;
            }

            await repository.InsertAsync(
                new AnticheatBot(normalized) { GroupId = group.Id },
                cancellationToken
            );
            added.Add(FormatMention(normalized));
        }

        if (added.Count == 1)
        {
            await this.ReplyAsync(message, localizer["BotAdded", added[0]], cancellationToken);
        }
        else if (added.Count > 1)
        {
            await this.ReplyAsync(
                message,
                localizer["BotsAdded", string.Join(", ", added)],
                cancellationToken
            );
        }
        else if (alreadyRegistered.Count > 0)
        {
            await this.ReplyAsync(
                message,
                localizer["BotAlreadyRegistered", string.Join(", ", alreadyRegistered)],
                cancellationToken
            );
        }
        else
        {
            await this.ReplyAsync(message, localizer["InvalidBotUsername"], cancellationToken);
        }
    }

    private async Task HandleRemoveAsync(
        Message message,
        ChatEntity group,
        string[] botArgs,
        CancellationToken cancellationToken
    )
    {
        if (botArgs.Length == 0)
        {
            if (message.ReplyToMessage is null)
            {
                await this.ReplyAsync(message, localizer["Help"], cancellationToken);
                return;
            }

            var sourceBot = AnticheatService.ExtractSourceBot(message.ReplyToMessage);
            if (sourceBot is null)
            {
                await this.ReplyAsync(message, localizer["ReplyNotABot"], cancellationToken);
                return;
            }

            var existing = await repository.FindAsync(
                group.Id,
                sourceBot.Id,
                sourceBot.Username,
                cancellationToken
            );
            if (existing is null)
            {
                await this.ReplyAsync(message, localizer["BotNotFound"], cancellationToken);
                return;
            }

            await repository.DeleteAsync(existing, cancellationToken);
            await this.ReplyAsync(
                message,
                localizer["BotRemoved", FormatMention(existing.BotUsername)],
                cancellationToken
            );
            return;
        }

        var removed = new List<string>();
        foreach (var raw in botArgs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var normalized = NormalizeUsername(raw);
            if (string.IsNullOrEmpty(normalized))
            {
                continue;
            }

            var existing = await repository.FindAsync(
                group.Id,
                null,
                normalized,
                cancellationToken
            );
            if (existing is not null)
            {
                await repository.DeleteAsync(existing, cancellationToken);
                removed.Add(FormatMention(existing.BotUsername));
            }
        }

        if (removed.Count == 1)
        {
            await this.ReplyAsync(message, localizer["BotRemoved", removed[0]], cancellationToken);
        }
        else if (removed.Count > 1)
        {
            await this.ReplyAsync(
                message,
                localizer["BotsRemoved", string.Join(", ", removed)],
                cancellationToken
            );
        }
        else
        {
            await this.ReplyAsync(message, localizer["BotNotFound"], cancellationToken);
        }
    }

    private async Task HandleListAsync(
        Message message,
        ChatEntity group,
        CancellationToken cancellationToken
    )
    {
        var bots = await repository.GetByGroupIdAsync(group.Id, cancellationToken);
        var text =
            bots.Count > 0
                ? localizer[
                    "List",
                    string.Join("\n", bots.Select(b => $"• {FormatMention(b.BotUsername)}"))
                ]
                : localizer["ListEmpty"];
        await this.ReplyAsync(message, text, cancellationToken);
    }

    private Task ReplyAsync(Message message, string text, CancellationToken cancellationToken) =>
        client.SendMessageAsync(
            text,
            chatId: message.Chat.Id,
            parseMode: FormatStyles.HTML,
            replyParameters: new()
            {
                AllowSendingWithoutReply = true,
                MessageId = message.MessageId,
            },
            cancellationToken: cancellationToken
        );

    private static string NormalizeUsername(string username) =>
        username.Trim().TrimStart('@').ToLowerInvariant();

    private static bool IsValidBotUsername(string normalizedUsername) =>
        BotUsernamePattern().IsMatch(normalizedUsername)
        && normalizedUsername.EndsWith("bot", StringComparison.OrdinalIgnoreCase);

    private static string FormatMention(string normalizedUsername) =>
        $"@{HtmlTextFormatter.EncodeHtmlCharacters(normalizedUsername)}";
}
