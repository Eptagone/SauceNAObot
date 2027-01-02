// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.App.Resources;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Exceptions;
using SauceNAO.Core.Exceptions.Sauce;
using SauceNAO.Core.Models;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.UpdatingMessages;
using SauceModel = SauceNAO.Core.Models.Sauce;

namespace SauceNAO.App.Features.Sauce;

sealed class SauceHandler(
    ITelegramBotClient client,
    IContextProvider contextProvider,
    IMediaUrlGenerator urlGenerator,
    ISauceNAOClient snao,
    ISearchHistoryRepository searchHistory,
    IMediaFileRepository mediaRepository,
    IApiKeyRepository apiKeyRepository,
    IAnticheatService anticheat,
    IBetterStringLocalizer<SauceHandler> localizer
) : ISauceHandler
{
    public Task HandleAsync(MediaTarget target, CancellationToken cancellationToken = default) =>
        this.HandleAsync(target, 55, cancellationToken);

    public async Task HandleAsync(
        MediaTarget target,
        float similarity,
        CancellationToken cancellationToken = default
    )
    {
        if (
            await anticheat.TryBlockAsync(
                target.Message,
                target.MediaMessage ?? target.Message,
                cancellationToken
            )
        )
        {
            return;
        }

        await client.SendChatActionAsync(
            target.Message.Chat.Id,
            ChatActions.Typing,
            cancellationToken: cancellationToken
        );

        var message = target.Message;
        var replyMessageId = target.MediaMessage?.MessageId ?? message.MessageId;
        if (target.Media.Sauces.Any() && (DateTimeOffset.Now - target.Media.UpdatedAt).Days < 10)
        {
            var u = await contextProvider.LoadAsync(message, cancellationToken);
            var sauces = target.Media.Sauces.Where(s => s.Similarity >= similarity);
            if (!sauces.Any())
            {
                throw new SauceNotFoundException(
                    message,
                    await urlGenerator.GenerateSafeAsync(target, cancellationToken)
                );
            }
            var (text, keyboard) = this.CookSauces(sauces);
            await client.ReplyAsync(
                message,
                text,
                parseMode: FormatStyles.HTML,
                replyMarkup: keyboard,
                replyToMessageId: replyMessageId,
                cancellationToken: cancellationToken
            );
            await this.UpdateHistoryAsync(u, target.Media, similarity, cancellationToken);
            return;
        }

        var apiKeys = await this.GetShuffledApiKeysAsync(message, cancellationToken);
        var user = await contextProvider.LoadAsync(message, cancellationToken);
        var sentMessage = await client.ReplyAsync(
            message,
            localizer["Searching"],
            parseMode: FormatStyles.HTML,
            replyToMessageId: replyMessageId,
            cancellationToken: cancellationToken
        );

        string searchUrl;
        try
        {
            searchUrl = await urlGenerator.GenerateAsync(target, cancellationToken);
        }
        catch (DownloadFailedException exp)
        {
            exp.SentMessage = sentMessage;
            throw;
        }

        var allSauces = await this.SearchWithApiKeysAsync(
            message,
            sentMessage,
            apiKeys,
            searchUrl,
            cancellationToken
        );
        target.Media.Sauces = [.. allSauces];
        await mediaRepository.UpdateAsync(target.Media, cancellationToken);

        var matchingSauces = allSauces.Where(s => s.Similarity >= similarity).ToList();
        if (matchingSauces.Count == 0)
        {
            throw new SauceNotFoundException(
                message,
                await urlGenerator.GenerateSafeAsync(target, cancellationToken)
            )
            {
                SentMessage = sentMessage,
            };
        }

        var (resultText, resultKeyboard) = this.CookSauces(matchingSauces);
        await client.EditMessageTextAsync(
            message.Chat.Id,
            sentMessage.MessageId,
            text: resultText,
            parseMode: FormatStyles.HTML,
            replyMarkup: resultKeyboard,
            cancellationToken: cancellationToken
        );
        await this.UpdateHistoryAsync(user, target.Media, similarity, cancellationToken);
    }

    public async Task HandleUrlAsync(
        Message message,
        string imageUrl,
        float similarity = 55,
        CancellationToken cancellationToken = default
    )
    {
        if (
            await anticheat.TryBlockAsync(
                message,
                message.ReplyToMessage ?? message,
                cancellationToken
            )
        )
        {
            return;
        }

        await client.SendChatActionAsync(
            message.Chat.Id,
            ChatActions.Typing,
            cancellationToken: cancellationToken
        );

        var apiKeys = await this.GetShuffledApiKeysAsync(message, cancellationToken);
        await contextProvider.LoadAsync(message, cancellationToken);
        var sentMessage = await client.ReplyAsync(
            message,
            localizer["Searching"],
            parseMode: FormatStyles.HTML,
            replyToMessageId: message.ReplyToMessage?.MessageId ?? message.MessageId,
            cancellationToken: cancellationToken
        );

        var allSauces = await this.SearchWithApiKeysAsync(
            message,
            sentMessage,
            apiKeys,
            imageUrl,
            cancellationToken
        );
        var matchingSauces = allSauces.Where(s => s.Similarity >= similarity).ToList();
        if (matchingSauces.Count == 0)
        {
            throw new SauceNotFoundException(message, Uri.EscapeDataString(imageUrl))
            {
                SentMessage = sentMessage,
            };
        }

        var (resultText, resultKeyboard) = this.CookSauces(matchingSauces);
        await client.EditMessageTextAsync(
            message.Chat.Id,
            sentMessage.MessageId,
            text: resultText,
            parseMode: FormatStyles.HTML,
            replyMarkup: resultKeyboard,
            cancellationToken: cancellationToken
        );
    }

    public ValueTuple<string, InlineKeyboardMarkup> CookSauces(
        IEnumerable<SauceModel> sauces,
        int maxLength = 4096
    ) => SauceFormatter.Format(sauces, localizer, maxLength);

    private async Task<ApiKey[]> GetShuffledApiKeysAsync(
        Message message,
        CancellationToken cancellationToken
    )
    {
        var privateKeys = await apiKeyRepository.GetByUserIdAsync(
            message.From!.Id,
            cancellationToken
        );
        var publicKeys = await apiKeyRepository.GetPublicKeysAsync(cancellationToken);
        var apiKeys = privateKeys.Concat(publicKeys).ToArray();
        if (apiKeys.Length == 0)
        {
            throw new NoApiKeysException(message);
        }

        Random.Shared.Shuffle(apiKeys);
        return apiKeys;
    }

    private async Task<IReadOnlyList<SauceModel>> SearchWithApiKeysAsync(
        Message message,
        Message sentMessage,
        ApiKey[] apiKeys,
        string searchUrl,
        CancellationToken cancellationToken
    )
    {
        SauceNAOException? lastException = null;
        for (int i = 0; i < apiKeys.Length; i++)
        {
            var key = apiKeys[i];
            try
            {
                return (
                    await snao.SearchByUrlAsync(searchUrl, key.Value, cancellationToken)
                ).ToList();
            }
            catch (SearchLimitReachedException exp)
            {
                lastException = exp;
                if (i == apiKeys.Length - 1)
                {
                    throw new SauceException(message, exp) { SentMessage = sentMessage };
                }
            }
            catch (InvalidApiKeyException exp)
            {
                lastException = exp;
                await apiKeyRepository.DeleteAsync(key, cancellationToken);
                if (i == apiKeys.Length - 1)
                {
                    throw new SauceException(message, exp) { SentMessage = sentMessage };
                }
            }
            catch (SauceNAOException exp)
            {
                throw new SauceException(message, exp) { SentMessage = sentMessage };
            }
            catch (Exception exp)
            {
                throw new UnknownMessageException(message, exp) { SentMessage = sentMessage };
            }
        }

        throw new SauceException(message, lastException) { SentMessage = sentMessage };
    }

    private async Task UpdateHistoryAsync(
        UserEntity user,
        MediaFile media,
        float similarity,
        CancellationToken cancellationToken
    )
    {
        var record = await searchHistory.FirstWithMediaAndSimilarityAsync(
            user.Id,
            media.Id,
            similarity,
            cancellationToken
        );
        if (record is null)
        {
            record = new SearchRecord(similarity) { Media = media, User = user };
            await searchHistory.InsertAsync(record, cancellationToken);
            return;
        }

        await searchHistory.UpdateAsync(record, cancellationToken);
    }
}
