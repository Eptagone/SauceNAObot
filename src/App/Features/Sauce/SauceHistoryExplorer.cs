// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.App.Resources;
using SauceNAO.Core;
using SauceNAO.Core.Data;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.InlineMode;
using SauceModel = SauceNAO.Core.Models.Sauce;

namespace SauceNAO.App.Features.Sauce;

/// <summary>
/// Handles inline queries
/// </summary>
sealed class SauceHistoryExplorer(
    IContextProvider contextProvider,
    ISearchHistoryRepository historyRepository,
    ISauceHandler sauceHandler,
    IBetterStringLocalizer<SauceHistoryExplorer> localizer,
    ITelegramBotClient client
) : IInlineQueryHandler
{
    private const int PageSize = 10;
    private const int MaxCaptionLength = 1024;
    private const int MaxMessageLength = 4096;
    private const int MaxTitleLength = 120;
    private const int MaxDescriptionLength = 120;

    public async Task<bool> TryHandleAsync(
        InlineQuery inlineQuery,
        CancellationToken cancellationToken = default
    )
    {
        await this.HandleAsync(inlineQuery, cancellationToken);
        return true;
    }

    private async Task HandleAsync(InlineQuery inlineQuery, CancellationToken cancellationToken)
    {
        var offset =
            int.TryParse(inlineQuery.Offset, out var parsedOffset) && parsedOffset >= 0
                ? parsedOffset
                : 0;

        var fetched = (
            await historyRepository.SearchAsync(
                inlineQuery.From.Id,
                inlineQuery.Query,
                PageSize + 1,
                offset,
                cancellationToken
            )
        ).ToList();

        var hasMore = fetched.Count > PageSize;
        var items = hasMore ? fetched.Take(PageSize).ToList() : fetched;

        await contextProvider.LoadAsync(inlineQuery.From, cancellationToken);

        var results = items
            .Select(record =>
            {
                var sauces = record
                    .Media.Sauces.Where(s => s.Similarity >= record.Similarity)
                    .ToList();
                var maxTextLength =
                    record.Media.MediaType == TelegramMediaType.Sticker
                        ? MaxMessageLength
                        : MaxCaptionLength;
                var (sauceText, keyboard) = sauceHandler.CookSauces(sauces, maxTextLength);
                var (title, description) = this.BuildPreviewMetadata(
                    sauces,
                    record.Media.MediaType
                );
                var id = record.Id.ToString();

                InlineQueryResult result = record.Media.MediaType switch
                {
                    TelegramMediaType.Animation => new InlineQueryResultCachedGif
                    {
                        Id = id,
                        GifFileId = record.Media.FileId,
                        Title = title,
                        Caption = sauceText,
                        ParseMode = FormatStyles.HTML,
                        ReplyMarkup = keyboard,
                    },
                    TelegramMediaType.Photo => new InlineQueryResultCachedPhoto
                    {
                        Id = id,
                        PhotoFileId = record.Media.FileId,
                        Title = title,
                        Description = description,
                        Caption = sauceText,
                        ParseMode = FormatStyles.HTML,
                        ReplyMarkup = keyboard,
                    },
                    TelegramMediaType.Sticker => new InlineQueryResultCachedSticker
                    {
                        Id = id,
                        StickerFileId = record.Media.FileId,
                        InputMessageContent = new InputTextMessageContent(
                            string.IsNullOrEmpty(sauceText) ? title : sauceText
                        )
                        {
                            ParseMode = FormatStyles.HTML,
                        },
                        ReplyMarkup = keyboard,
                    },
                    TelegramMediaType.Video => new InlineQueryResultCachedVideo
                    {
                        Id = id,
                        VideoFileId = record.Media.FileId,
                        Title = title,
                        Description = description,
                        Caption = sauceText,
                        ParseMode = FormatStyles.HTML,
                        ReplyMarkup = keyboard,
                    },
                    _ => new InlineQueryResultCachedDocument
                    {
                        Id = id,
                        DocumentFileId = record.Media.FileId,
                        Title = title,
                        Description = description,
                        Caption = sauceText,
                        ParseMode = FormatStyles.HTML,
                        ReplyMarkup = keyboard,
                    },
                };
                return result;
            })
            .ToList();

        if (results.Count == 0 && offset == 0)
        {
            var hasSearchQuery = !string.IsNullOrWhiteSpace(inlineQuery.Query);
            var text = hasSearchQuery ? localizer["HistoryNoMatches"] : localizer["HistoryEmpty"];
            results.Add(
                new InlineQueryResultArticle
                {
                    Id = hasSearchQuery ? "no-matches" : "empty",
                    Title = text,
                    InputMessageContent = new InputTextMessageContent(text),
                }
            );
        }

        var answer = new AnswerInlineQueryArgs(inlineQuery.Id, results.ToArray())
        {
            NextOffset = hasMore ? (offset + items.Count).ToString() : null,
            IsPersonal = true,
#if DEBUG
            CacheTime = 8,
#else
            CacheTime = 20,
#endif
        };

        await client.AnswerInlineQueryAsync(answer, cancellationToken: cancellationToken);
    }

    private (string Title, string Description) BuildPreviewMetadata(
        IReadOnlyList<SauceModel> sauces,
        TelegramMediaType mediaType
    )
    {
        var title = sauces.Select(s => s.Title).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var characters = sauces
            .Select(s => s.Characters)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var material = sauces
            .Select(s => s.Material)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var author = sauces
            .Select(s => s.Author)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        var rawTitle = title ?? characters ?? material ?? author ?? localizer["Untitled"];
        var descriptionParts = new[] { characters, material, author }
            .Where(v =>
                !string.IsNullOrWhiteSpace(v)
                && !string.Equals(v, rawTitle, StringComparison.OrdinalIgnoreCase)
            )
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var resolvedTitle = Truncate(rawTitle, MaxTitleLength);
        var description =
            descriptionParts.Count > 0
                ? Truncate(string.Join(" • ", descriptionParts), MaxDescriptionLength)
                : mediaType.ToString();

        return (resolvedTitle, description);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length > maxLength ? value[..(maxLength - 1)] + "…" : value;
}
