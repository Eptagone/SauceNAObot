// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SauceNAO.App.Features.Sauce;
using SauceNAO.App.Resources;
using SauceNAO.App.Services;
using SauceNAO.Core;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Entities.UserAggregate;
using SauceNAO.Core.Models;
using SauceNAO.Infrastructure.Data;
using SauceNAO.Infrastructure.Data.Repositories;
using SauceNAO.Tests.TestDoubles;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.InlineMode;

namespace SauceNAO.Tests;

public class HistorySearchTests
{
    private static BetterStringLocalizerFactory CreateFactory() =>
        new(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance
        );

    private sealed class StubSearchHistoryRepository(IReadOnlyList<SearchRecord> records)
        : ISearchHistoryRepository
    {
        public int ClearCalls { get; private set; }
        public int LastLimit { get; private set; }
        public int LastOffset { get; private set; }

        public Task ClearUserHistoryAsync(
            long userId,
            CancellationToken cancellationToken = default
        )
        {
            this.ClearCalls++;
            return Task.CompletedTask;
        }

        public Task<int> DeleteOlderThanAsync(
            DateTimeOffset cutoff,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(0);

        public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(records.Count);

        public Task DeleteAsync(
            SearchRecord entity,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;

        public Task<SearchRecord?> FirstWithMediaAndSimilarityAsync(
            long userId,
            int mediaId,
            float similarity,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<SearchRecord?>(null);

        public Task<SearchRecord> InsertAsync(
            SearchRecord entity,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(entity);

        public Task<IEnumerable<SearchRecord>> SearchAsync(
            long userId,
            string? searchTerm = null,
            int limit = 10,
            int offset = 0,
            CancellationToken cancellationToken = default
        )
        {
            this.LastLimit = limit;
            this.LastOffset = offset;
            return Task.FromResult<IEnumerable<SearchRecord>>(
                records.Skip(offset).Take(limit).ToList()
            );
        }

        public Task<SearchRecord> UpdateAsync(
            SearchRecord entity,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(entity);
    }

    private static SearchRecord CreateRecord(
        int id,
        TelegramMediaType mediaType = TelegramMediaType.Photo,
        params Sauce[] sauces
    ) =>
        new(55)
        {
            Id = id,
            Media = new MediaFile($"u-{id}", $"file-{id}")
            {
                Id = id,
                MediaType = mediaType,
                Sauces = sauces.ToList(),
            },
        };

    [Test]
    public async Task SearchHistoryRepository_ParseTokensAndTranslatesPostgresQuery()
    {
        var tokens = SearchHistoryRepository.ParseSearchTokens("  Rem   rezero rem a b c d e f  ");
        await Assert.That(tokens).IsEquivalentTo(["Rem", "rezero", "a", "b", "c", "d"]);
        await Assert.That(SearchHistoryRepository.ParseSearchTokens("   \t\n ")).IsEmpty();

        var options = new DbContextOptionsBuilder<SnaoDbContext>()
            .UseNpgsql("Host=localhost;Database=snao")
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var context = new SnaoDbContext(options);
        var repo = new SearchHistoryRepository(context);

        var multiWordSql = repo.BuildSearchQuery(42, "ReZero Rem pixiv", 11, 0).ToQueryString();
        await Assert.That(multiWordSql).Contains("ILIKE");
        await Assert.That(multiWordSql).Contains("ORDER BY");
        await Assert.That(multiWordSql).Contains("LIMIT");

        var whitespaceSql = repo.BuildSearchQuery(42, "   ", 11, 0).ToQueryString();
        await Assert.That(whitespaceSql).DoesNotContain("ILIKE");
    }

    [Test]
    public async Task SauceHistoryExplorer_DistinguishesEmptyNoMatchesAndEndOfPagination()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var botClient = new FakeTelegramBotClient();
        var sauceHandler = new SauceHandler(
            botClient,
            new FakeContextProvider(cultureContext),
            new FakeMediaUrlGenerator(),
            new FakeSauceNAOClient(),
            new FakeSearchHistoryRepository(),
            new FakeMediaFileRepository(),
            new FakeApiKeyRepository(),
            new FakeAnticheatService(),
            new BetterStringLocalizer<SauceHandler>(factory, cultureContext)
        );
        var repo = new StubSearchHistoryRepository([]);
        var explorer = new SauceHistoryExplorer(
            new FakeContextProvider(cultureContext),
            repo,
            sauceHandler,
            new BetterStringLocalizer<SauceHistoryExplorer>(factory, cultureContext),
            botClient
        );

        var user = new User { Id = 10, FirstName = "Alice" };

        // 1. Empty history on page 0 -> HistoryEmpty
        await explorer.TryHandleAsync(
            new InlineQuery
            {
                Id = "q1",
                From = user,
                Query = "",
                Offset = "",
            }
        );
        var emptyAnswer = (AnswerInlineQueryArgs)botClient.Calls.Last().Args!;
        await Assert.That(emptyAnswer.Results.Count()).IsEqualTo(1);
        var emptyArticle = (InlineQueryResultArticle)emptyAnswer.Results.Single();
        await Assert.That(emptyArticle.Id).IsEqualTo("empty");
        await Assert.That(emptyArticle.Title).IsEqualTo("You haven't searched anything yet.");
        await Assert.That(emptyAnswer.NextOffset).IsNull();

        // 2. Non-empty search query with no matches on page 0 -> HistoryNoMatches
        await explorer.TryHandleAsync(
            new InlineQuery
            {
                Id = "q2",
                From = user,
                Query = "unknown_character",
                Offset = "",
            }
        );
        var noMatchAnswer = (AnswerInlineQueryArgs)botClient.Calls.Last().Args!;
        var noMatchArticle = (InlineQueryResultArticle)noMatchAnswer.Results.Single();
        await Assert.That(noMatchArticle.Id).IsEqualTo("no-matches");
        await Assert.That(noMatchArticle.Title).IsEqualTo("No matching sauces found.");

        // 3. Past end of pagination (offset > 0) -> empty list (no fake article)
        await explorer.TryHandleAsync(
            new InlineQuery
            {
                Id = "q3",
                From = user,
                Query = "",
                Offset = "10",
            }
        );
        var endAnswer = (AnswerInlineQueryArgs)botClient.Calls.Last().Args!;
        await Assert.That(endAnswer.Results).IsEmpty();
        await Assert.That(endAnswer.NextOffset).IsNull();

        // 4. Malformed / negative offset safely clamped to 0
        await explorer.TryHandleAsync(
            new InlineQuery
            {
                Id = "q4",
                From = user,
                Query = "",
                Offset = "-5",
            }
        );
        await Assert.That(repo.LastOffset).IsEqualTo(0);
    }

    [Test]
    public async Task SauceHistoryExplorer_UsesLookaheadPaginationStableIdsCaptionLimitAndSmartMetadata()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var botClient = new FakeTelegramBotClient();
        var sauceHandler = new SauceHandler(
            botClient,
            new FakeContextProvider(cultureContext),
            new FakeMediaUrlGenerator(),
            new FakeSauceNAOClient(),
            new FakeSearchHistoryRepository(),
            new FakeMediaFileRepository(),
            new FakeApiKeyRepository(),
            new FakeAnticheatService(),
            new BetterStringLocalizer<SauceHandler>(factory, cultureContext)
        );

        var longCharacters = string.Join(", ", Enumerable.Range(1, 150).Select(i => $"Char{i}"));
        var records = Enumerable
            .Range(1, 11)
            .Select(i =>
                CreateRecord(
                    id: 100 + i,
                    mediaType: i == 2 ? TelegramMediaType.Sticker : TelegramMediaType.Photo,
                    new Sauce
                    {
                        Similarity = 90,
                        Title = i == 1 ? null : $"Art {i}",
                        Characters = i == 1 ? longCharacters : "Rem",
                        Material = "Re:Zero",
                        Author = "ArtistName",
                        Links = [$"https://www.pixiv.net/artworks/{i}"],
                    }
                )
            )
            .ToList();

        var repo = new StubSearchHistoryRepository(records);
        var explorer = new SauceHistoryExplorer(
            new FakeContextProvider(cultureContext),
            repo,
            sauceHandler,
            new BetterStringLocalizer<SauceHistoryExplorer>(factory, cultureContext),
            botClient
        );
        var user = new User { Id = 10, FirstName = "Alice" };

        // Page 1: 11 records available -> returns 10 with NextOffset = "10"
        await explorer.TryHandleAsync(
            new InlineQuery
            {
                Id = "p1",
                From = user,
                Query = "",
                Offset = "",
            }
        );
        var page1 = (AnswerInlineQueryArgs)botClient.Calls.Last().Args!;
        var page1Results = page1.Results.ToList();
        await Assert.That(page1Results.Count).IsEqualTo(10);
        await Assert.That(page1.NextOffset).IsEqualTo("10");
        await Assert.That(page1.IsPersonal).IsTrue();
        await Assert.That(page1.CacheTime!.Value).IsLessThanOrEqualTo(20);

        // First result: photo with missing title & huge characters -> caption <= 1024, title <= 120, stable ID "101", smart description
        var firstPhoto = (InlineQueryResultCachedPhoto)page1Results[0];
        await Assert.That(firstPhoto.Id).IsEqualTo("101");
        await Assert.That(firstPhoto.Caption!.Length).IsLessThanOrEqualTo(1024);
        await Assert.That(firstPhoto.Title!.Length).IsLessThanOrEqualTo(120);
        await Assert.That(firstPhoto.Title).StartsWith("Char1, Char2");
        await Assert.That(firstPhoto.Description).IsEqualTo("Re:Zero • ArtistName");

        // Second result: sticker has stable ID "102"
        var secondSticker = (InlineQueryResultCachedSticker)page1Results[1];
        await Assert.That(secondSticker.Id).IsEqualTo("102");

        // Third result: photo with title -> description shows Characters • Material • Author
        var thirdPhoto = (InlineQueryResultCachedPhoto)page1Results[2];
        await Assert.That(thirdPhoto.Title).IsEqualTo("Art 3");
        await Assert.That(thirdPhoto.Description).IsEqualTo("Rem • Re:Zero • ArtistName");

        // Page 2: only 1 remaining record -> NextOffset is null
        await explorer.TryHandleAsync(
            new InlineQuery
            {
                Id = "p2",
                From = user,
                Query = "",
                Offset = "10",
            }
        );
        var page2 = (AnswerInlineQueryArgs)botClient.Calls.Last().Args!;
        await Assert.That(page2.Results.Count()).IsEqualTo(1);
        await Assert.That(page2.NextOffset).IsNull();
    }

    [Test]
    public async Task HistoryCommand_HandlesCaseInsensitiveClearAndPrefillsInlineQuery()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var botClient = new FakeTelegramBotClient();
        var repo = new StubSearchHistoryRepository([]);
        var command = new HistoryCommand(
            new FakeContextProvider(cultureContext),
            repo,
            new BetterStringLocalizer<HistoryCommand>(factory, cultureContext),
            botClient
        );

        var dm = new Message
        {
            MessageId = 1,
            Chat = new Chat { Id = 10, Type = ChatTypes.Private },
            From = new User { Id = 10, FirstName = "Alice" },
        };

        // Case-insensitive CLEAR
        await command.InvokeAsync(dm, ["CLEAR"], default);
        await Assert.That(repo.ClearCalls).IsEqualTo(1);

        // /history rem rezero -> pre-fills SwitchInlineQueryCurrentChat with "rem rezero"
        await command.InvokeAsync(dm, ["rem", "rezero"], default);
        var call = botClient.Calls.Last(c => c.Method == MethodNames.SendMessage);
        var buttonQuery = call
            .ArgsJson.GetProperty("reply_markup")
            .GetProperty("inline_keyboard")[0][0]
            .GetProperty("switch_inline_query_current_chat")
            .GetString();
        await Assert.That(buttonQuery).IsEqualTo("rem rezero");
    }
}
