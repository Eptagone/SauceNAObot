// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SauceNAO.App.Features.Anticheats;
using SauceNAO.App.Features.Sauce;
using SauceNAO.App.Resources;
using SauceNAO.App.Services.Media;
using SauceNAO.Core;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Models;
using SauceNAO.Infrastructure.Data;
using SauceNAO.Infrastructure.Data.Repositories;
using SauceNAO.Tests.TestDoubles;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Tests;

public class AnticheatTests
{
    private static BetterStringLocalizerFactory CreateFactory() =>
        new(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance
        );

    private static Message CreateGroupMessage(
        long fromId = 10,
        string? text = null,
        Message? replyTo = null
    ) =>
        new()
        {
            MessageId = 50,
            Chat = new Chat
            {
                Id = -1001,
                Type = ChatTypes.Supergroup,
                Title = "Game Group",
            },
            From = new User { Id = fromId, FirstName = "Player" },
            Text = text,
            ReplyToMessage = replyTo,
        };

    [Test]
    public async Task AnticheatService_BlocksDirectInlineAndForwardedBotMessages_AndBackfillsId()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var repo = new FakeAnticheatBotRepository([
            new AnticheatBot("waifugamebot") { GroupId = 0, BotUserId = null },
        ]);
        var botClient = new FakeTelegramBotClient();
        var service = new AnticheatService(
            new FakeContextProvider(cultureContext),
            repo,
            new BetterStringLocalizer<AnticheatService>(factory, cultureContext),
            botClient
        );

        var gameBot = new User
        {
            Id = 777,
            IsBot = true,
            FirstName = "WaifuGame",
            Username = "WaifuGameBot",
        };
        var request = CreateGroupMessage();

        // 1. Direct message from bot (also backfills BotUserId)
        var directBlocked = await service.TryBlockAsync(
            request,
            new Message { From = gameBot, Chat = request.Chat }
        );
        await Assert.That(directBlocked).IsTrue();
        await Assert.That(repo.Bots[0].BotUserId).IsEqualTo(777);
        await Assert.That(repo.UpdateCount).IsEqualTo(1);

        // 2. Inline ViaBot message
        var viaBotBlocked = await service.TryBlockAsync(
            request,
            new Message
            {
                From = new User { Id = 99, FirstName = "Human" },
                ViaBot = gameBot,
                Chat = request.Chat,
            }
        );
        await Assert.That(viaBotBlocked).IsTrue();

        // 3. Forwarded message from bot
        var forwardedBlocked = await service.TryBlockAsync(
            request,
            new Message
            {
                From = new User { Id = 99, FirstName = "Human" },
                ForwardOrigin = new MessageOriginUser { SenderUser = gameBot, Date = 1 },
                Chat = request.Chat,
            }
        );
        await Assert.That(forwardedBlocked).IsTrue();

        // 4. Unregistered bot is allowed
        var otherAllowed = await service.TryBlockAsync(
            request,
            new Message
            {
                From = new User
                {
                    Id = 888,
                    IsBot = true,
                    FirstName = "Other",
                    Username = "OtherBot",
                },
                Chat = request.Chat,
            }
        );
        await Assert.That(otherAllowed).IsFalse();

        // 5. Private chat is never blocked
        var dmMessage = new Message
        {
            MessageId = 1,
            Chat = new Chat { Id = 10, Type = ChatTypes.Private },
            From = new User { Id = 10, FirstName = "Player" },
        };
        var dmBlocked = await service.TryBlockAsync(
            dmMessage,
            new Message { From = gameBot, Chat = dmMessage.Chat }
        );
        await Assert.That(dmBlocked).IsFalse();

        var sentTexts = botClient
            .Calls.Where(c => c.Method == MethodNames.SendMessage)
            .Select(c => c.GetStringArg("text"))
            .ToList();
        await Assert.That(sentTexts.Count).IsEqualTo(3);
        await Assert.That(sentTexts.All(t => t == "Ups, no cheating my friend!")).IsTrue();
    }

    [Test]
    public async Task SauceHandler_AndTempCommand_AbortBeforeSearchingWhenBlocked()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var botClient = new FakeTelegramBotClient();
        var anticheat = new FakeAnticheatService(shouldBlock: true);

        var sauceHandler = new SauceHandler(
            botClient,
            new FakeContextProvider(cultureContext),
            new FakeMediaUrlGenerator(),
            new FakeSauceNAOClient(),
            new FakeSearchHistoryRepository(),
            new FakeMediaFileRepository(),
            new FakeApiKeyRepository(),
            anticheat,
            new BetterStringLocalizer<SauceHandler>(factory, cultureContext)
        );

        var media = new MediaFile("u1", "f1")
        {
            MediaType = TelegramMediaType.Photo,
            UpdatedAt = DateTimeOffset.UtcNow,
            Sauces = [new Sauce { Similarity = 95, Title = "Cached Character" }],
        };
        var request = CreateGroupMessage();
        await sauceHandler.HandleAsync(new MediaTarget(media, request), 55);

        await Assert.That(anticheat.CallCount).IsEqualTo(1);
        await Assert.That(botClient.Calls.Count).IsEqualTo(0);

        // TempCommand should also abort before sending "GeneratingTmpUrl"
        var tempCommand = new TempCommand(
            new FakeContextProvider(cultureContext),
            botClient,
            new MediaExtractor(new FakeMediaFileRepository()),
            new FakeMediaUrlGenerator(),
            anticheat,
            new BetterStringLocalizer<TempCommand>(factory, cultureContext)
        );

        var botPhotoMsg = new Message
        {
            MessageId = 49,
            Chat = request.Chat,
            Photo =
            [
                new PhotoSize
                {
                    FileUniqueId = "u1",
                    FileId = "f1",
                    FileSize = 100,
                },
            ],
        };
        await tempCommand.InvokeAsync(
            CreateGroupMessage(text: "/temp", replyTo: botPhotoMsg),
            [],
            default
        );

        await Assert.That(anticheat.CallCount).IsEqualTo(2);
        await Assert.That(botClient.Calls.Any(c => c.Method == MethodNames.SendMessage)).IsFalse();
    }

    [Test]
    public async Task AnticheatCommand_EnforcesGroupAdminAndSupportsAddListRemoveClear()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var repo = new FakeAnticheatBotRepository();
        var botClient = new FakeTelegramBotClient
        {
            OnCallAsync = (method, _, _) =>
            {
                if (method == MethodNames.GetChatAdministrators)
                {
                    IEnumerable<ChatMember> admins =
                    [
                        new ChatMemberAdministrator
                        {
                            User = new User { Id = 1, FirstName = "Admin" },
                        },
                    ];
                    return Task.FromResult<object?>(admins);
                }
                return Task.FromResult<object?>(null);
            },
        };

        var command = new AnticheatCommand(
            new FakeContextProvider(cultureContext),
            repo,
            new BetterStringLocalizer<AnticheatCommand>(factory, cultureContext),
            botClient
        );

        // Non-admin is ignored
        await command.InvokeAsync(
            CreateGroupMessage(fromId: 999),
            ["add", "@GuessCharBot"],
            default
        );
        await Assert.That(repo.Bots.Count).IsEqualTo(0);

        // Admin adds by @username
        await command.InvokeAsync(CreateGroupMessage(fromId: 1), ["add", "@GuessCharBot"], default);
        await Assert.That(repo.Bots.Count).IsEqualTo(1);
        await Assert.That(repo.Bots[0].BotUsername).IsEqualTo("guesscharbot");

        // Admin adds via reply (captures BotUserId)
        var botReply = new Message
        {
            From = new User
            {
                Id = 555,
                IsBot = true,
                FirstName = "Quiz",
                Username = "AnimeQuizBot",
            },
        };
        await command.InvokeAsync(
            CreateGroupMessage(fromId: 1, replyTo: botReply),
            ["add"],
            default
        );
        await Assert.That(repo.Bots.Count).IsEqualTo(2);
        await Assert
            .That(repo.Bots.Single(b => b.BotUsername == "animequizbot").BotUserId)
            .IsEqualTo(555);

        // Invalid username rejected
        await command.InvokeAsync(CreateGroupMessage(fromId: 1), ["add", "@notabotuser"], default);
        await Assert.That(repo.Bots.Count).IsEqualTo(2);

        // List includes both bots
        await command.InvokeAsync(CreateGroupMessage(fromId: 1), ["list"], default);
        var listText = botClient
            .Calls.Last(c => c.Method == MethodNames.SendMessage)
            .GetStringArg("text");
        await Assert.That(listText).Contains("@animequizbot");
        await Assert.That(listText).Contains("@guesscharbot");

        // Remove by username
        await command.InvokeAsync(
            CreateGroupMessage(fromId: 1),
            ["remove", "@GuessCharBot"],
            default
        );
        await Assert.That(repo.Bots.Count).IsEqualTo(1);

        // Clear remaining
        await command.InvokeAsync(CreateGroupMessage(fromId: 1), ["clear"], default);
        await Assert.That(repo.Bots.Count).IsEqualTo(0);
    }

    private sealed class TestSnaoDbContext(DbContextOptions options) : SnaoDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.GetDefaultValueSql() == "now()")
                    {
                        property.SetDefaultValueSql("CURRENT_TIMESTAMP");
                    }
                }
            }
        }
    }

    [Test]
    public async Task AnticheatBotRepository_SupportsFindUniqueAndCascadeDelete()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SnaoDbContext>()
            .UseSqlite(connection)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;
        await using var context = new TestSnaoDbContext(options);
        await context.Database.EnsureCreatedAsync();

        var chatRepo = new ChatRepository(context);
        var group = await chatRepo.UpsertFromMessageAsync(CreateGroupMessage(), default);

        var repo = new AnticheatBotRepository(context);
        await repo.InsertAsync(
            new AnticheatBot("waifubot") { GroupId = group.Id, BotUserId = 12345 },
            default
        );

        var byId = await repo.FindAsync(group.Id, 12345, null, default);
        var byName = await repo.FindAsync(group.Id, null, "@WaifuBot", default);
        await Assert.That(byId).IsNotNull();
        await Assert.That(byName).IsNotNull();

        // Duplicate (group_id, bot_username) fails unique constraint
        await Assert
            .That(() =>
                repo.InsertAsync(new AnticheatBot("waifubot") { GroupId = group.Id }, default)
            )
            .Throws<DbUpdateException>();

        // Deleting the group cascades to anticheat_bots
        await chatRepo.DeleteAsync(group, default);
        await Assert.That(await repo.CountAsync(default)).IsEqualTo(0);
    }
}
