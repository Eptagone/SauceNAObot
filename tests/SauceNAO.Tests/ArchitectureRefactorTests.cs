// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using SauceNAO.App.Features.ApiKeys;
using SauceNAO.App.Features.Help;
using SauceNAO.App.Features.Sauce;
using SauceNAO.App.Resources;
using SauceNAO.App.Services;
using SauceNAO.Core.Services;
using SauceNAO.Tests.TestDoubles;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Extensions.Commands;

namespace SauceNAO.Tests;

public class ArchitectureRefactorTests
{
    [Test]
    public async Task BotInfoProvider_FetchesUsernameOnlyOnceUnderConcurrency()
    {
        var botClient = new FakeTelegramBotClient
        {
            OnCallAsync = async (method, _, ct) =>
            {
                if (method == MethodNames.GetMe)
                {
                    await Task.Delay(20, ct);
                    return new BotFullInfo { Id = 1, Username = "SauceNAOBot" };
                }
                return null;
            },
        };

        var services = new ServiceCollection();
        services.AddScoped<ITelegramBotClient>(_ => botClient);
        using var provider = services.BuildServiceProvider();
        using var botInfo = new BotInfoProvider(
            provider.GetRequiredService<IServiceScopeFactory>()
        );

        var results = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(_ => botInfo.GetUsernameAsync())
        );

        await Assert.That(botClient.Calls.Count(c => c.Method == MethodNames.GetMe)).IsEqualTo(1);
        await Assert.That(results.All(r => r == "SauceNAOBot")).IsTrue();
    }

    [Test]
    public async Task CommandRegistry_ResolvesCommandsAndAliases()
    {
        var commandTypes = typeof(SauceCommand)
            .Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.IsAssignableTo(typeof(ICommandHandler)));
        var registry = new CommandRegistry(commandTypes);

        await Assert.That(registry.TryGetCommandType("sauce", out var sauceType)).IsTrue();
        await Assert.That(sauceType).IsEqualTo(typeof(SauceCommand));

        await Assert.That(registry.TryGetCommandType("source", out var aliasType)).IsTrue();
        await Assert.That(aliasType).IsEqualTo(typeof(SauceCommand));

        await Assert.That(registry.TryGetCommandType("salsa", out var salsaType)).IsTrue();
        await Assert.That(salsaType).IsEqualTo(typeof(SauceCommand));

        await Assert.That(registry.TryGetCommandType("historial", out var historyType)).IsTrue();
        await Assert.That(historyType).IsEqualTo(typeof(HistoryCommand));

        await Assert.That(registry.TryGetCommandType("ayuda", out var helpAliasType)).IsTrue();
        await Assert.That(helpAliasType).IsEqualTo(typeof(HelpCommand));

        await Assert.That(registry.TryGetCommandType("apikeys", out var apiKeyType)).IsTrue();
        await Assert.That(apiKeyType).IsEqualTo(typeof(ApiKeyCommand));

        await Assert.That(registry.TryGetCommandType("unknown_cmd", out _)).IsFalse();
    }

    [BotCommand("basecmd", "Base command", ["basealias"])]
    private abstract class BaseTestCommand : ICommandHandler
    {
        public Task InvokeAsync(Message message, string[] args, CancellationToken ct) =>
            Task.CompletedTask;
    }

    [BotCommand("derivedcmd", "Derived command")]
    private sealed class DerivedTestCommand : BaseTestCommand { }

    [Test]
    public async Task CommandRegistry_DoesNotInheritBaseClassAttributes()
    {
        var registry = new CommandRegistry([typeof(DerivedTestCommand)]);

        await Assert.That(registry.TryGetCommandType("derivedcmd", out var derivedType)).IsTrue();
        await Assert.That(derivedType).IsEqualTo(typeof(DerivedTestCommand));
        await Assert.That(registry.TryGetCommandType("basecmd", out _)).IsFalse();
        await Assert.That(registry.TryGetCommandType("basealias", out _)).IsFalse();
    }

    [Test]
    public async Task StateManager_IsolatesStatePerUserInSameChat()
    {
        var cache = new InMemoryDistributedCache();
        using var provider = new ServiceCollection().BuildServiceProvider();
        var stateManager = new StateManager(cache, provider);

        var user1Msg = new Message
        {
            Chat = new Chat { Id = -100, Type = ChatTypes.Supergroup },
            From = new User { Id = 1, FirstName = "Alice" },
        };
        var user2Msg = new Message
        {
            Chat = new Chat { Id = -100, Type = ChatTypes.Supergroup },
            From = new User { Id = 2, FirstName = "Bob" },
        };

        await stateManager.UpdateAsync(user1Msg, new DeleteApiKeyState("alice-key"), default);
        await stateManager.UpdateAsync(user2Msg, new DeleteApiKeyState("bob-key"), default);

        var state1 = await stateManager.GetAsync<DeleteApiKeyState>(user1Msg, default);
        var state2 = await stateManager.GetAsync<DeleteApiKeyState>(user2Msg, default);

        await Assert.That(state1?.Name).IsEqualTo("alice-key");
        await Assert.That(state2?.Name).IsEqualTo("bob-key");
    }

    [Test]
    public async Task ContextProvider_MemoizesUserWithinSameScope()
    {
        var userRepo = new FakeUserRepository();
        var cultureContext = new CultureContext();
        var contextProvider = new ContextProvider(
            userRepo,
            new FakeChatRepository(),
            cultureContext
        );

        var msg = new Message
        {
            Chat = new Chat { Id = 100, Type = ChatTypes.Private },
            From = new User
            {
                Id = 42,
                FirstName = "Alice",
                LanguageCode = "es",
            },
        };

        await contextProvider.LoadAsync(msg, default);
        await contextProvider.LoadAsync(msg, default);

        await Assert.That(userRepo.UpsertCount).IsEqualTo(1);
        await Assert.That(cultureContext.Culture?.Name).IsEqualTo("es");
    }
}
