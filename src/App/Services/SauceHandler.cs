// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Text;
using SauceNAO.App.Resources;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Entities.UserAggregate;
using SauceNAO.Core.Exceptions;
using SauceNAO.Core.Exceptions.Sauce;
using SauceNAO.Core.Models;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Extensions;
using Telegram.BotAPI.UpdatingMessages;

namespace SauceNAO.App.Services;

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
    private static readonly IReadOnlyDictionary<string, string> SITES = new Dictionary<
        string,
        string
    >()
    {
        { "pixiv", "Pixiv" },
        { "danbooru", "Danbooru" },
        { "gelbooru", "Gelbooru" },
        { "sankaku", "Sankaku" },
        { "anime-pictures.net", "Anime Pictures" },
        { "yande.re", "Yandere" },
        { "imdb", "IMDB" },
        { "deviantart", "Deviantart" },
        { "patreon", "Patreon" },
        { "anilist", "AniList" },
        { "artstation", "ArtStation" },
        { "twitter", "Twitter" },
        { "x.com", "X" },
        { "nijie.info", "Nijie" },
        { "pawoo.net", "Pawoo" },
        { "seiga.nicovideo.jp", "Seiga Nicovideo" },
        { "tumblr.com", "Tumblr" },
        { "anidb.net", "Anidb" },
        { "sankakucomplex.com", "Sankaku" },
        { "mangadex.org", "MangaDex" },
        { "mangaupdates.com", "MangaUpdates" },
        { "myanimelist.net", "MyAnimeList" },
        { "furaffinity.net", "FurAffinity" },
        { "fakku.net", "FAKKU!" },
        { "nhentai.net", "nhentai" },
        { "e-hentai.org", "E-Hentai" },
        { "e621.net", "e621" },
        { "kemono.su", "Kemono" },
    };

    public async Task HandleAsync(MediaTarget target, CancellationToken cancellationToken = default)
    {
        await this.HandleAsync(target, 55, cancellationToken);
    }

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
            await client.SendMessageAsync(
                text,
                chatId: message.Chat.Id,
                parseMode: FormatStyles.HTML,
                replyParameters: new()
                {
                    MessageId = target.MediaMessage?.MessageId ?? message.MessageId,
                    AllowSendingWithoutReply = true,
                },
                replyMarkup: keyboard,
                cancellationToken: cancellationToken
            );
            await this.UpdateHistoryAsync(u, target.Media, similarity, cancellationToken);
            return;
        }

        var apiKeys = await this.GetShuffledApiKeysAsync(message, cancellationToken);
        var user = await contextProvider.LoadAsync(message, cancellationToken);
        var sentMessage = await client.SendMessageAsync(
            localizer["Searching"],
            chatId: message.Chat.Id,
            parseMode: FormatStyles.HTML,
            replyParameters: new()
            {
                AllowSendingWithoutReply = true,
                MessageId = target.MediaMessage?.MessageId ?? target.Message.MessageId,
            },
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
        var sentMessage = await client.SendMessageAsync(
            localizer["Searching"],
            chatId: message.Chat.Id,
            parseMode: FormatStyles.HTML,
            replyParameters: new()
            {
                AllowSendingWithoutReply = true,
                MessageId = message.ReplyToMessage?.MessageId ?? message.MessageId,
            },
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

    private async Task<IReadOnlyList<Sauce>> SearchWithApiKeysAsync(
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

    public ValueTuple<string, InlineKeyboardMarkup> CookSauces(
        IEnumerable<Sauce> sauces,
        int maxLength = 4096
    )
    {
        var builder = new StringBuilder();
        var title = sauces.Select(s => s.Title).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var author = sauces.Select(s => s.Author).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var characters = sauces
            .Select(s => s.Characters)
            .FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var material = sauces.Select(s => s.Material).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var part = sauces.Select(r => r.Part).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var year = sauces.Select(r => r.Year).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var estimationTime = sauces
            .Select(r => r.EstimationTime)
            .FirstOrDefault(v => !string.IsNullOrEmpty(v));

        var maxMessageLength = Math.Max(1, maxLength);

        // Add the title to the sauce.
        if (!string.IsNullOrEmpty(title))
        {
            AppendFormattedLine(builder, HtmlTextFormatter.Bold(title), maxMessageLength);
            if (builder.Length + Environment.NewLine.Length <= maxMessageLength)
            {
                builder.AppendLine();
            }
        }
        // Characters
        if (!string.IsNullOrEmpty(characters))
        {
            var label = characters.Contains(',') ? localizer["Characters"] : localizer["Character"];
            AppendField(builder, label, characters, maxMessageLength);
        }
        // Material
        if (!string.IsNullOrEmpty(material))
        {
            AppendField(builder, localizer["Material"], material, maxMessageLength);
        }
        // Part
        if (!string.IsNullOrEmpty(part))
        {
            AppendField(builder, localizer["Part"], part, maxMessageLength);
        }
        // Creator
        if (!string.IsNullOrEmpty(author))
        {
            AppendField(builder, localizer["Creator"], author, maxMessageLength);
        }
        // Year
        if (!string.IsNullOrEmpty(year))
        {
            AppendField(builder, localizer["Year"], year, maxMessageLength);
        }
        // Estimation Time
        if (!string.IsNullOrEmpty(estimationTime))
        {
            AppendField(builder, localizer["EstimationTime"], estimationTime, maxMessageLength);
        }

        var keyboard = new InlineKeyboardBuilder();
        foreach (var originalUrl in sauces.SelectMany(r => r.Links).Distinct())
        {
            // Validate the URL.
            if (!Uri.IsWellFormedUriString(originalUrl, UriKind.Absolute))
            {
                continue;
            }
            // Validate bad URLs like:
            // "https://art.nhttps://www.furaffinity.net/view/59728913/gfiles.com/images/6416000/6416521_1672979_wildblur_untitled-6416521.b61209a6093e030e4fd03825117abadb.png?f1738443385"
            if (originalUrl.Split("://").Length > 2)
            {
                continue;
            }

            var finalUrl = originalUrl;
            var text = "URL";
            // Fix Pixiv URLs
            if (originalUrl.Contains("i.pximg.net"))
            {
                string pid = Path.GetFileNameWithoutExtension(originalUrl);
                finalUrl = $"https://www.pixiv.net/artworks/{pid.Split('_')[0]}";
            }
            // Fix Kemono URLs
            else if (originalUrl.Contains("kemono.party"))
            {
                finalUrl = originalUrl.Replace("kemono.party", "kemono.su");
            }

            // Get the site name from the URL.
            foreach (var site in SITES)
            {
                if (finalUrl.Contains(site.Key))
                {
                    text = site.Value;
                    break;
                }
            }

            // Append a new row if the last row has 3 buttons.
            if (keyboard.Any() && keyboard.Last().Count() >= 3)
            {
                keyboard.AppendRow();
            }
            // Append the button to the buttons.
            keyboard.AppendUrl(text, finalUrl);
        }

        var sauceMsg = builder.ToString();
        if (string.IsNullOrWhiteSpace(sauceMsg))
        {
            sauceMsg = "Unknown sauce";
        }

        // Return the sauce and the buttons.
        return (sauceMsg, new InlineKeyboardMarkup(keyboard));
    }

    private static void AppendFormattedLine(StringBuilder builder, string line, int maxLength)
    {
        if (builder.Length + line.Length + Environment.NewLine.Length <= maxLength)
        {
            builder.AppendLine(line);
        }
    }

    private static void AppendField(
        StringBuilder builder,
        string label,
        string value,
        int maxLength
    )
    {
        var prefix = HtmlTextFormatter.Bold($"{label}: ");
        var available = maxLength - builder.Length - prefix.Length - Environment.NewLine.Length;
        if (available <= 0)
        {
            return;
        }

        var encoded = HtmlTextFormatter.EncodeHtmlCharacters(value);
        if (encoded.Length > available)
        {
            // Trim raw value iteratively so we never split an HTML entity.
            var trimmed = value;
            while (trimmed.Length > 0)
            {
                trimmed = trimmed[..Math.Min(trimmed.Length - 1, available)];
                encoded = HtmlTextFormatter.EncodeHtmlCharacters(trimmed) + "...";
                if (encoded.Length <= available)
                {
                    break;
                }
            }
            if (encoded.Length > available)
            {
                return;
            }
        }

        builder.Append(prefix);
        builder.AppendLine(encoded);
    }
}
