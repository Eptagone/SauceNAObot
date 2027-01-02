// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SauceNAO.App.Exceptions;
using SauceNAO.App.Features.ApiKeys;
using SauceNAO.App.Features.Misc;
using SauceNAO.App.Features.Sauce;
using SauceNAO.App.Resources;
using SauceNAO.App.Services;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Exceptions;
using SauceNAO.Core.Exceptions.ApiKeys;
using SauceNAO.Core.Models;
using SauceNAO.Tests.TestDoubles;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.InlineMode;

namespace SauceNAO.Tests;

public class HandlerAndCommandFixesTests
{
    private static BetterStringLocalizerFactory CreateFactory() =>
        new(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance
        );

    private static Message CreatePrivateMessage(string? text = null, int messageId = 10) =>
        new()
        {
            MessageId = messageId,
            Chat = new Chat { Id = 100, Type = ChatTypes.Private },
            From = new User { Id = 200, FirstName = "Alice" },
            Text = text,
        };

    [Test]
    public async Task DeleteApiKeyHandler_InvalidInput_RepromptsWithoutInfiniteLoop()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var stateManager = new FakeStateManager();
        stateManager.SetState(new DeleteApiKeyState("mykey"));

        var apiKeyRepo = new FakeApiKeyRepository([new ApiKey("mykey", "secret")]);
        var botClient = new FakeTelegramBotClient();
        var handler = new DeleteApiKeyHandler(
            stateManager,
            new FakeContextProvider(cultureContext),
            apiKeyRepo,
            new BetterStringLocalizer<DeleteApiKeyHandler>(factory, cultureContext),
            botClient
        );

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var handled = await handler.TryContinueAsync(CreatePrivateMessage("maybe"), cts.Token);

        await Assert.That(handled).IsTrue();
        await Assert.That(stateManager.HasState<DeleteApiKeyState>()).IsTrue();
        var sendCall = botClient.Calls.Single(c => c.Method == MethodNames.SendMessage);
        await Assert
            .That(sendCall.GetStringArg("text"))
            .IsEqualTo("Are you sure you want to delete your apikey?");
    }

    [Test]
    public async Task DeleteApiKeyHandler_NoInput_SendsTranslatedDeletionCancelledMessage()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var stateManager = new FakeStateManager();
        stateManager.SetState(new DeleteApiKeyState("mykey"));

        var apiKeyRepo = new FakeApiKeyRepository([new ApiKey("mykey", "secret")]);
        var botClient = new FakeTelegramBotClient();
        var handler = new DeleteApiKeyHandler(
            stateManager,
            new FakeContextProvider(cultureContext),
            apiKeyRepo,
            new BetterStringLocalizer<DeleteApiKeyHandler>(factory, cultureContext),
            botClient
        );

        await handler.TryContinueAsync(CreatePrivateMessage("No"), CancellationToken.None);

        await Assert.That(stateManager.HasState<DeleteApiKeyState>()).IsFalse();
        var sendCall = botClient.Calls.Single(c => c.Method == MethodNames.SendMessage);
        await Assert.That(sendCall.GetStringArg("text")).IsEqualTo("Deletion cancelled.");
    }

    [Test]
    public async Task ApiKeyCommand_List_HtmlEncodesKeyNameAndValue_AndLoadsContextOnce()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var contextProvider = new FakeContextProvider(cultureContext);
        var apiKeyRepo = new FakeApiKeyRepository([new ApiKey("<script>&", "val<1>&2")]);
        var botClient = new FakeTelegramBotClient();

        var command = new ApiKeyCommand(
            new FakeStateManager(),
            apiKeyRepo,
            contextProvider,
            new BetterStringLocalizer<ApiKeyCommand>(factory, cultureContext),
            botClient
        );

        await command.InvokeAsync(CreatePrivateMessage("/apikeys list"), ["list"], default);

        await Assert.That(contextProvider.LoadCount).IsEqualTo(1);
        var sendCall = botClient.Calls.Single(c => c.Method == MethodNames.SendMessage);
        var text = sendCall.GetStringArg("text");
        await Assert.That(text).Contains("&lt;script&gt;&amp;");
        await Assert.That(text).Contains("val&lt;1&gt;&amp;2");
        await Assert.That(text).DoesNotContain("<script>");
    }

    [Test]
    public async Task ApiKeyExceptionHandler_LoadsContextBeforeLocalizing()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var botClient = new FakeTelegramBotClient();

        var handler = new ApiKeyExceptionHandler(
            new FakeContextProvider(cultureContext, languageCode: "es"),
            new BetterStringLocalizer<ApiKeyExceptionHandler>(factory, cultureContext),
            botClient
        );

        var handled = await handler.TryHandleAsync(
            new ApiKeyNameAlreadyExistsException(CreatePrivateMessage()),
            CancellationToken.None
        );

        await Assert.That(handled).IsTrue();
        var sendCall = botClient.Calls.Single(c => c.Method == MethodNames.SendMessage);
        await Assert
            .That(sendCall.GetStringArg("text"))
            .Contains("Ya tienes una clave API con este nombre");
    }

    [Test]
    public async Task SetLangCommand_WithoutArgs_LoadsContextBeforeLocalizingHelp()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var botClient = new FakeTelegramBotClient();

        var command = new SetLangCommand(
            new FakeContextProvider(cultureContext, languageCode: "es"),
            botClient,
            new FakeUserRepository(),
            new FakeChatRepository(),
            new BetterStringLocalizer<SetLangCommand>(factory, cultureContext)
        );

        await command.InvokeAsync(CreatePrivateMessage("/setlang"), [], CancellationToken.None);

        var sendCall = botClient.Calls.Single(c => c.Method == MethodNames.SendMessage);
        await Assert.That(sendCall.GetStringArg("text")).Contains("idioma");
    }

    [Test]
    public async Task CommandExceptionHandler_EditMessageText_PassesTextNotBusinessConnectionId()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var botClient = new FakeTelegramBotClient();

        var handler = new CommandExceptionHandler(
            new FakeContextProvider(cultureContext),
            NullLogger<CommandExceptionHandler>.Instance,
            new BetterStringLocalizer<CommandExceptionHandler>(factory, cultureContext),
            botClient
        );

        var received = CreatePrivateMessage("/sauce", messageId: 10);
        var sent = CreatePrivateMessage("Searching...", messageId: 20);
        var exception = new CommandException("sauce", received, new Exception("boom"))
        {
            SentMessage = sent,
        };

        var handled = await handler.TryHandleAsync(exception, CancellationToken.None);

        await Assert.That(handled).IsTrue();
        var editCall = botClient.Calls.Single(c => c.Method == MethodNames.EditMessageText);
        await Assert
            .That(editCall.GetStringArg("text"))
            .IsEqualTo("An error occurred while processing your command.");
        await Assert.That(editCall.HasArg("business_connection_id")).IsFalse();
    }

    [Test]
    public async Task SauceHandler_CookSauces_FixesPixivUrlAndTruncatesHtmlSafely()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var handler = new SauceHandler(
            new FakeTelegramBotClient(),
            new FakeContextProvider(cultureContext),
            new FakeMediaUrlGenerator(),
            new FakeSauceNAOClient(),
            new FakeSearchHistoryRepository(),
            new FakeMediaFileRepository(),
            new FakeApiKeyRepository(),
            new FakeAnticheatService(),
            new BetterStringLocalizer<SauceHandler>(factory, cultureContext)
        );

        var longCharacters = string.Join(", ", Enumerable.Repeat("A & B <C>", 500));
        var sauce = new Sauce
        {
            Title = "Test Artwork",
            Characters = longCharacters,
            Links = ["https://i.pximg.net/img-original/img/2026/01/01/12345678_p0.png"],
        };

        var (text, keyboard) = handler.CookSauces([sauce]);

        await Assert.That(text.Length).IsLessThanOrEqualTo(4096);
        await Assert.That(text).Contains("<b>Characters: </b>");
        await Assert.That(text.EndsWith("..." + Environment.NewLine)).IsTrue();

        var button = keyboard.InlineKeyboard.SelectMany(r => r).Single();
        await Assert.That(button.Text).IsEqualTo("Pixiv");
        await Assert.That(button.Url).IsEqualTo("https://www.pixiv.net/artworks/12345678");
    }

    [Test]
    public async Task SauceHistoryExplorer_PassesInlineQueryWithoutSplittingCharacters()
    {
        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var historyRepo = new FakeSearchHistoryRepository();
        var botClient = new FakeTelegramBotClient();
        var sauceHandler = new SauceHandler(
            botClient,
            new FakeContextProvider(cultureContext),
            new FakeMediaUrlGenerator(),
            new FakeSauceNAOClient(),
            historyRepo,
            new FakeMediaFileRepository(),
            new FakeApiKeyRepository(),
            new FakeAnticheatService(),
            new BetterStringLocalizer<SauceHandler>(factory, cultureContext)
        );

        var explorer = new SauceHistoryExplorer(
            new FakeContextProvider(cultureContext),
            historyRepo,
            sauceHandler,
            new BetterStringLocalizer<SauceHistoryExplorer>(factory, cultureContext),
            botClient
        );

        await explorer.TryHandleAsync(
            new InlineQuery
            {
                Id = "q1",
                From = new User { Id = 42, FirstName = "Bob" },
                Query = "hatsune miku",
                Offset = string.Empty,
            }
        );

        await Assert.That(historyRepo.LastSearchTerm).IsEqualTo("hatsune miku");
    }

    [Test]
    public async Task ApiKeyCommand_SupportsApikeyAliasAndCaseInsensitiveRemoveAliases()
    {
        var registry = new CommandRegistry([typeof(ApiKeyCommand)]);
        await Assert.That(registry.TryGetCommandType("apikeys", out var t1)).IsTrue();
        await Assert.That(registry.TryGetCommandType("apikey", out var t2)).IsTrue();
        await Assert.That(t1).IsEqualTo(typeof(ApiKeyCommand));
        await Assert.That(t2).IsEqualTo(typeof(ApiKeyCommand));

        var factory = CreateFactory();
        var cultureContext = new CultureContext();
        var dm = new Message
        {
            MessageId = 1,
            Chat = new Chat { Id = 10, Type = ChatTypes.Private },
            From = new User { Id = 10, FirstName = "Alice" },
        };

        foreach (var verb in new[] { "remove", "REMOVE", "delete", "del", "rm" })
        {
            var stateManager = new FakeStateManager();
            var command = new ApiKeyCommand(
                stateManager,
                new FakeApiKeyRepository(),
                new FakeContextProvider(cultureContext),
                new BetterStringLocalizer<ApiKeyCommand>(factory, cultureContext),
                new FakeTelegramBotClient()
            );

            await command.InvokeAsync(dm, [verb, "mykey", "--FORCE"], default);
            var dispatched = await stateManager.GetAsync<DeleteApiKeyState>(dm, default);
            await Assert.That(dispatched).IsNotNull();
            await Assert.That(dispatched!.Name).IsEqualTo("mykey");
            await Assert.That(dispatched.ConfirmDelete).IsTrue();
        }
    }
}
