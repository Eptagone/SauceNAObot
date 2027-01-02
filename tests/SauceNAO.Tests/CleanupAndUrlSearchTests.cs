// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SauceNAO.App;
using SauceNAO.App.Features.Sauce;
using SauceNAO.App.Resources;
using SauceNAO.App.Services;
using SauceNAO.Core;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Entities.UserAggregate;
using SauceNAO.Core.Exceptions.Media;
using SauceNAO.Core.Exceptions.Sauce;
using SauceNAO.Core.Models;
using SauceNAO.Core.Services;
using SauceNAO.Infrastructure.Data;
using SauceNAO.Infrastructure.Data.Repositories;
using SauceNAO.Tests.TestDoubles;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Tests;

public class CleanupAndUrlSearchTests
{
    private sealed class TestSnaoDbContext(DbContextOptions options) : SnaoDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            var utcTicksConverter = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks,
                v => new DateTimeOffset(v, TimeSpan.Zero)
            );
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTimeOffset))
                    {
                        property.SetDefaultValueSql(null);
                        property.SetValueConverter(utcTicksConverter);
                    }
                    else if (property.GetDefaultValueSql() == "now()")
                    {
                        property.SetDefaultValueSql("CURRENT_TIMESTAMP");
                    }
                }
            }
        }
    }

    private sealed class RecordingSauceHandler : ISauceHandler
    {
        public string? LastUrl { get; private set; }
        public float? LastSimilarity { get; private set; }
        public MediaTarget? LastMediaTarget { get; private set; }

        public Task HandleAsync(
            MediaTarget target,
            CancellationToken cancellationToken = default
        ) => this.HandleAsync(target, 55, cancellationToken);

        public Task HandleAsync(
            MediaTarget target,
            float similarity,
            CancellationToken cancellationToken = default
        )
        {
            this.LastMediaTarget = target;
            this.LastSimilarity = similarity;
            return Task.CompletedTask;
        }

        public Task HandleUrlAsync(
            Message message,
            string imageUrl,
            float similarity = 55,
            CancellationToken cancellationToken = default
        )
        {
            this.LastUrl = imageUrl;
            this.LastSimilarity = similarity;
            return Task.CompletedTask;
        }

        public ValueTuple<string, InlineKeyboardMarkup> CookSauces(
            IEnumerable<Sauce> sauces,
            int maxLength = 4096
        ) => (string.Empty, new InlineKeyboardMarkup([]));
    }

    private sealed class StubSauceNAOClient(IEnumerable<Sauce> sauces) : ISauceNAOClient
    {
        public string? LastUrl { get; private set; }

        public Task<bool> IsPremiumAsync(
            string apikey,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(true);

        public Task<IEnumerable<Sauce>> SearchByUrlAsync(
            string url,
            string apiKey,
            CancellationToken cancellationToken = default
        )
        {
            this.LastUrl = url;
            return Task.FromResult(sauces);
        }
    }

    private static BetterStringLocalizerFactory CreateFactory() =>
        new(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance
        );

    [Test]
    public async Task HistoryCleanupWorker_EnforcesOneMonthSearchAndTwoMonthUnreferencedMediaRetention()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<SnaoDbContext>()
            .UseSqlite(connection)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;

        await using (var seedContext = new TestSnaoDbContext(dbOptions))
        {
            await seedContext.Database.EnsureCreatedAsync();

            var now = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);

            var userA = new UserEntity(1, "Alice");
            var userB = new UserEntity(2, "Bob");
            seedContext.Users.AddRange(userA, userB);

            // 1. Old search (35d) + old media (70d) -> BOTH deleted
            var mediaOldBoth = new MediaFile("u-old-both", "f1")
            {
                MediaType = TelegramMediaType.Photo,
                UpdatedAt = now.AddDays(-70),
            };
            // 2. Old search (35d) + media < 2 months (45d) -> search deleted, media KEPT
            var mediaYoungOrphan = new MediaFile("u-young-orphan", "f2")
            {
                MediaType = TelegramMediaType.Photo,
                UpdatedAt = now.AddDays(-45),
            };
            // 3. Old media (90d) shared by old search (40d) + fresh search (5d) -> old search deleted, fresh search & media KEPT
            var mediaSharedOld = new MediaFile("u-shared-old", "f3")
            {
                MediaType = TelegramMediaType.Photo,
                UpdatedAt = now.AddDays(-90),
            };
            // 4. Unreferenced old media (65d) -> deleted
            var mediaAlreadyOrphan = new MediaFile("u-already-orphan", "f4")
            {
                MediaType = TelegramMediaType.Photo,
                UpdatedAt = now.AddDays(-65),
            };

            seedContext.MediaFiles.AddRange(
                mediaOldBoth,
                mediaYoungOrphan,
                mediaSharedOld,
                mediaAlreadyOrphan
            );

            seedContext.SearchRecords.AddRange(
                new SearchRecord(55)
                {
                    User = userA,
                    Media = mediaOldBoth,
                    UpdatedAt = now.AddDays(-35),
                },
                new SearchRecord(55)
                {
                    User = userA,
                    Media = mediaYoungOrphan,
                    UpdatedAt = now.AddDays(-35),
                },
                new SearchRecord(55)
                {
                    User = userA,
                    Media = mediaSharedOld,
                    UpdatedAt = now.AddDays(-40),
                },
                new SearchRecord(55)
                {
                    User = userB,
                    Media = mediaSharedOld,
                    UpdatedAt = now.AddDays(-5),
                }
            );

            await seedContext.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddScoped<SnaoDbContext>(_ => new TestSnaoDbContext(dbOptions));
        services.AddScoped<ISearchHistoryRepository, SearchHistoryRepository>();
        services.AddScoped<IMediaFileRepository, MediaFileRepository>();
        await using var provider = services.BuildServiceProvider();

        var worker = new HistoryCleanupWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<HistoryCleanupWorker>.Instance
        );

        var runTime = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var (deletedRecords, deletedMedia) = await worker.CleanupOnceAsync(runTime);

        await Assert.That(deletedRecords).IsEqualTo(3);
        await Assert.That(deletedMedia).IsEqualTo(2);

        await using var verifyContext = new TestSnaoDbContext(dbOptions);
        var remainingRecords = await verifyContext.SearchRecords.ToListAsync();
        var remainingMedia = await verifyContext
            .MediaFiles.OrderBy(m => m.FileUniqueId)
            .Select(m => m.FileUniqueId)
            .ToListAsync();

        await Assert.That(remainingRecords.Count).IsEqualTo(1);
        await Assert.That(remainingMedia).IsEquivalentTo(["u-shared-old", "u-young-orphan"]);

        // Also verify both cleanup predicates translate cleanly to PostgreSQL SQL
        var npgsqlOptions = new DbContextOptionsBuilder<SnaoDbContext>()
            .UseNpgsql("Host=localhost;Database=snao")
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var pgContext = new SnaoDbContext(npgsqlOptions);
        var pgSearchSql = pgContext
            .SearchRecords.Where(s => s.UpdatedAt < runTime.AddMonths(-1))
            .ToQueryString();
        var pgMediaSql = pgContext
            .MediaFiles.Where(m =>
                m.UpdatedAt < runTime.AddMonths(-2)
                && !pgContext.SearchRecords.Any(s => s.Media.Id == m.Id)
            )
            .ToQueryString();
        await Assert.That(pgSearchSql).Contains("updated_at");
        await Assert.That(pgMediaSql).Contains("NOT EXISTS");
    }

    [Test]
    public async Task SauceCommand_TryValidatePublicImageUrl_AcceptsPublicUrlsAndRejectsUnsafeUrls()
    {
        // Valid public URLs
        await Assert
            .That(SauceCommand.TryValidatePublicImageUrl("https://i.imgur.com/abc.png", out _))
            .IsTrue();
        await Assert
            .That(
                SauceCommand.TryValidatePublicImageUrl("http://example.com/img.jpg?a=1&b=2", out _)
            )
            .IsTrue();
        await Assert
            .That(SauceCommand.TryValidatePublicImageUrl("https://1.1.1.1/test.png", out _))
            .IsTrue();

        // Unsafe / invalid URLs
        var rejected = new[]
        {
            "",
            "   ",
            "not-a-url",
            "file:///etc/passwd",
            "javascript:alert(1)",
            "ftp://example.com/a.jpg",
            "http://localhost/a.png",
            "http://127.0.0.1/a.png",
            "http://10.0.0.5/a.png",
            "http://172.16.0.1/a.png",
            "http://192.168.1.1/a.png",
            "http://169.254.169.254/latest/meta-data/",
            "http://[::1]/a.png",
            "http://[::ffff:127.0.0.1]/a.png",
            "http://[fc00::1]/a.png",
            "http://db:5432/a.png",
            "http://user:pass@example.com/a.png",
            "https://printer.local/a.png",
        };

        foreach (var url in rejected)
        {
            await Assert.That(SauceCommand.TryValidatePublicImageUrl(url, out _)).IsFalse();
        }
    }

    [Test]
    public async Task SauceCommand_ParsesUrlArgumentsSimilarityAndReplyUrl()
    {
        var handler = new RecordingSauceHandler();
        var command = new SauceCommand(new MediaExtractor(new FakeMediaFileRepository()), handler);
        var message = new Message
        {
            MessageId = 1,
            Chat = new Chat { Id = 10, Type = ChatTypes.Private },
            From = new User { Id = 10, FirstName = "Alice" },
        };

        // /sauce <url>
        await command.InvokeAsync(message, ["https://example.com/art.png"], default);
        await Assert.That(handler.LastUrl).IsEqualTo("https://example.com/art.png");
        await Assert.That(handler.LastSimilarity).IsEqualTo(55);

        // /sauce <similarity> <url>
        await command.InvokeAsync(message, ["75", "https://example.com/two.png"], default);
        await Assert.That(handler.LastUrl).IsEqualTo("https://example.com/two.png");
        await Assert.That(handler.LastSimilarity).IsEqualTo(75);

        // /sauce <url> <similarity> does NOT parse trailing similarity (CLI style: [similarity] <url>)
        await command.InvokeAsync(message, ["https://example.com/three.png", "82"], default);
        await Assert.That(handler.LastUrl).IsEqualTo("https://example.com/three.png");
        await Assert.That(handler.LastSimilarity).IsEqualTo(55);

        // Replying /sauce 65 to a message containing a URL
        var replyMsg = new Message
        {
            MessageId = 2,
            Chat = message.Chat,
            From = message.From,
            ReplyToMessage = new Message
            {
                MessageId = 1,
                Chat = message.Chat,
                Text = "  https://example.com/reply.jpg  ",
            },
        };
        await command.InvokeAsync(replyMsg, ["65"], default);
        await Assert.That(handler.LastUrl).IsEqualTo("https://example.com/reply.jpg");
        await Assert.That(handler.LastSimilarity).IsEqualTo(65);

        // Private IP rejected -> throws InvalidPhotoException
        await Assert
            .That(() => command.InvokeAsync(message, ["http://127.0.0.1/secret.png"], default))
            .Throws<InvalidPhotoException>();
    }

    [Test]
    public async Task SauceHandler_HandleUrlAsync_SearchesEscapesNotFoundAndRespectsAnticheat()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var botClient = new FakeTelegramBotClient();
        var snao = new StubSauceNAOClient([
            new Sauce
            {
                Similarity = 91.5f,
                Title = "Starry Night",
                Author = "Artist",
                Links = ["https://www.pixiv.net/artworks/123"],
            },
        ]);
        var apiKeys = new FakeApiKeyRepository([new ApiKey("pub", "key-1") { IsPublic = true }]);
        var handler = new SauceHandler(
            botClient,
            new FakeContextProvider(cultureContext),
            new FakeMediaUrlGenerator(),
            snao,
            new FakeSearchHistoryRepository(),
            new FakeMediaFileRepository(),
            apiKeys,
            new FakeAnticheatService(shouldBlock: false),
            new BetterStringLocalizer<SauceHandler>(factory, cultureContext)
        );

        var message = new Message
        {
            MessageId = 10,
            Chat = new Chat { Id = 10, Type = ChatTypes.Private },
            From = new User { Id = 10, FirstName = "Alice" },
        };

        // 1. Successful search edits message with cooked sauce
        await handler.HandleUrlAsync(message, "https://example.com/art.png", 55);
        await Assert.That(snao.LastUrl).IsEqualTo("https://example.com/art.png");
        var editCall = botClient.Calls.Last(c => c.Method == MethodNames.EditMessageText);
        await Assert.That(editCall.GetStringArg("text")).Contains("Starry Night");

        // 2. High similarity threshold -> SauceNotFoundException with escaped URL
        var urlWithQuery = "https://example.com/art.png?a=1&b=2";
        var ex = await Assert
            .That(() => handler.HandleUrlAsync(message, urlWithQuery, 99))
            .Throws<SauceNotFoundException>();
        await Assert.That(ex!.MediaUrl).IsEqualTo(Uri.EscapeDataString(urlWithQuery));
        await Assert.That(ex.SentMessage).IsNotNull();

        // 3. Anticheat blocked -> aborts immediately
        var blockedClient = new FakeTelegramBotClient();
        var blockedHandler = new SauceHandler(
            blockedClient,
            new FakeContextProvider(cultureContext),
            new FakeMediaUrlGenerator(),
            snao,
            new FakeSearchHistoryRepository(),
            new FakeMediaFileRepository(),
            apiKeys,
            new FakeAnticheatService(shouldBlock: true),
            new BetterStringLocalizer<SauceHandler>(factory, cultureContext)
        );
        await blockedHandler.HandleUrlAsync(message, "https://example.com/art.png", 55);
        await Assert.That(blockedClient.Calls).IsEmpty();
    }
}
