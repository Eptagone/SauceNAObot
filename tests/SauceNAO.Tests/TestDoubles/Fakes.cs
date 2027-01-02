// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using SauceNAO.App.Resources;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Entities.UserAggregate;
using SauceNAO.Core.Models;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.GettingUpdates;

namespace SauceNAO.Tests.TestDoubles;

sealed record BotCall(string Method, object? Args)
{
    public JsonElement ArgsJson => JsonSerializer.SerializeToElement(this.Args);

    public string? GetStringArg(string jsonPropertyName)
    {
        if (
            this.ArgsJson.ValueKind == JsonValueKind.Object
            && this.ArgsJson.TryGetProperty(jsonPropertyName, out var prop)
            && prop.ValueKind == JsonValueKind.String
        )
        {
            return prop.GetString();
        }
        return null;
    }

    public bool HasArg(string jsonPropertyName) =>
        this.ArgsJson.ValueKind == JsonValueKind.Object
        && this.ArgsJson.TryGetProperty(jsonPropertyName, out var prop)
        && prop.ValueKind != JsonValueKind.Null;
}

sealed class FakeTelegramBotClient : ITelegramBotClient
{
    private readonly ConcurrentQueue<BotCall> calls = new();

    public TelegramBotClientOptions Options { get; } = new("123456:TEST-TOKEN");

    public IReadOnlyList<BotCall> Calls => [.. this.calls];

    public Func<string, object?, CancellationToken, Task<object?>>? OnCallAsync { get; set; }

    public TResult CallMethod<TResult>(string method, object? args = null)
    {
        this.calls.Enqueue(new(method, args));
        return DefaultResult<TResult>();
    }

    public async Task<TResult> CallMethodAsync<TResult>(
        string method,
        object? args = null,
        CancellationToken cancellationToken = default
    )
    {
        this.calls.Enqueue(new(method, args));
        if (this.OnCallAsync is not null)
        {
            var result = await this.OnCallAsync(method, args, cancellationToken);
            if (result is TResult typed)
            {
                return typed;
            }
        }
        return DefaultResult<TResult>();
    }

    public BotResponse<TReturn> CallMethodDirect<TReturn>(string method, object? args = null) =>
        throw new NotImplementedException();

    public Task<BotResponse<TReturn>> CallMethodDirectAsync<TReturn>(
        string method,
        object? args = null,
        CancellationToken cancellationToken = default
    ) => throw new NotImplementedException();

    private static TResult DefaultResult<TResult>()
    {
        if (typeof(TResult) == typeof(bool))
        {
            return (TResult)(object)true;
        }
        if (typeof(TResult) == typeof(Message))
        {
            return (TResult)
                (object)
                    new Message
                    {
                        MessageId = 999,
                        Chat = new Chat { Id = 1 },
                    };
        }
        if (typeof(TResult) == typeof(IEnumerable<Update>))
        {
            return (TResult)(object)Array.Empty<Update>();
        }
        return default!;
    }
}

sealed class InMemoryDistributedCache : IDistributedCache
{
    private readonly ConcurrentDictionary<string, byte[]> store = new();

    public IReadOnlyCollection<string> Keys => [.. this.store.Keys];

    public byte[]? Get(string key) => this.store.TryGetValue(key, out var val) ? val : null;

    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) =>
        Task.FromResult(this.Get(key));

    public void Refresh(string key) { }

    public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;

    public void Remove(string key) => this.store.TryRemove(key, out _);

    public Task RemoveAsync(string key, CancellationToken token = default)
    {
        this.Remove(key);
        return Task.CompletedTask;
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) =>
        this.store[key] = [.. value];

    public Task SetAsync(
        string key,
        byte[] value,
        DistributedCacheEntryOptions options,
        CancellationToken token = default
    )
    {
        this.Set(key, value, options);
        return Task.CompletedTask;
    }
}

sealed class StubHttpMessageHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler
) : HttpMessageHandler
{
    public int RequestCount => this.requestCount;
    private int requestCount;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        Interlocked.Increment(ref this.requestCount);
        return handler(request, cancellationToken);
    }
}

sealed class FakeContextProvider(CultureContext? cultureContext = null, string? languageCode = null)
    : IContextProvider
{
    public int LoadCount { get; private set; }

    public Task<UserEntity> LoadAsync(Message message, CancellationToken cancellationToken)
    {
        this.LoadCount++;
        cultureContext?.SetCulture(languageCode);
        return Task.FromResult(
            new UserEntity(message.From?.Id ?? 1, message.From?.FirstName ?? "Test")
            {
                LanguageCode = languageCode,
            }
        );
    }

    public Task<UserEntity> LoadAsync(User user, CancellationToken cancellationToken)
    {
        this.LoadCount++;
        cultureContext?.SetCulture(languageCode);
        return Task.FromResult(
            new UserEntity(user.Id, user.FirstName) { LanguageCode = languageCode }
        );
    }

    public Task<(UserEntity user, ChatEntity? group)> LoadAllAsync(
        Message message,
        CancellationToken cancellationToken
    )
    {
        this.LoadCount++;
        cultureContext?.SetCulture(languageCode);
        var user = new UserEntity(message.From?.Id ?? 1, message.From?.FirstName ?? "Test")
        {
            LanguageCode = languageCode,
        };
        ChatEntity? group =
            message.Chat.Type == ChatTypes.Private
                ? null
                : new ChatEntity(message.Chat.Id, message.Chat.Title ?? "Group");
        return Task.FromResult((user, group));
    }
}

sealed class FakeStateManager : IStateManager
{
    private readonly Dictionary<string, object> states = new();

    public void SetState<TState>(TState state)
        where TState : class => this.states[typeof(TState).Name] = state;

    public bool HasState<TState>()
        where TState : class => this.states.ContainsKey(typeof(TState).Name);

    public Task DispatchAsync<TState>(
        Message message,
        TState state,
        CancellationToken cancellationToken
    )
        where TState : class
    {
        this.states[typeof(TState).Name] = state;
        return Task.CompletedTask;
    }

    public Task<TState?> GetAsync<TState>(Message message, CancellationToken cancellationToken)
        where TState : class =>
        Task.FromResult(
            this.states.TryGetValue(typeof(TState).Name, out var s) ? s as TState : null
        );

    public Task RemoveAsync<TState>(Message message, CancellationToken cancellationToken)
        where TState : class
    {
        this.states.Remove(typeof(TState).Name);
        return Task.CompletedTask;
    }

    public Task UpdateAsync<TState>(
        Message message,
        TState state,
        CancellationToken cancellationToken
    )
        where TState : class
    {
        this.states[typeof(TState).Name] = state;
        return Task.CompletedTask;
    }
}

sealed class FakeApiKeyRepository(IEnumerable<ApiKey>? initialKeys = null) : IApiKeyRepository
{
    public List<ApiKey> Keys { get; } = [.. (initialKeys ?? [])];

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(this.Keys.Count);

    public Task DeleteAsync(ApiKey entity, CancellationToken cancellationToken = default)
    {
        this.Keys.Remove(entity);
        return Task.CompletedTask;
    }

    public Task<IEnumerable<ApiKey>> GetByUserIdAsync(
        long userId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult<IEnumerable<ApiKey>>(this.Keys.ToList());

    public Task<IEnumerable<ApiKey>> GetPublicKeysAsync(
        CancellationToken cancellationToken = default
    ) => Task.FromResult<IEnumerable<ApiKey>>(this.Keys.Where(k => k.IsPublic).ToList());

    public Task<ApiKey> InsertAsync(ApiKey entity, CancellationToken cancellationToken = default)
    {
        this.Keys.Add(entity);
        return Task.FromResult(entity);
    }

    public Task<ApiKey> UpdateAsync(ApiKey entity, CancellationToken cancellationToken = default) =>
        Task.FromResult(entity);
}

sealed class FakeSearchHistoryRepository : ISearchHistoryRepository
{
    public string? LastSearchTerm { get; private set; }

    public Task ClearUserHistoryAsync(long userId, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<int> DeleteOlderThanAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(0);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task DeleteAsync(SearchRecord entity, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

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
        this.LastSearchTerm = searchTerm;
        return Task.FromResult<IEnumerable<SearchRecord>>([]);
    }

    public Task<SearchRecord> UpdateAsync(
        SearchRecord entity,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(entity);
}

sealed class FakeMediaFileRepository : IMediaFileRepository
{
    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task DeleteAsync(MediaFile entity, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<MediaFile?> GetByFileUniqueIdAsync(
        string fileUniqueId,
        CancellationToken cancellationToken
    ) => Task.FromResult<MediaFile?>(null);

    public Task<int> DeleteUnreferencedOlderThanAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(0);

    public Task<MediaFile> InsertAsync(
        MediaFile entity,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(entity);

    public Task<MediaFile> UpdateAsync(
        MediaFile entity,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(entity);
}

sealed class FakeUserRepository : IUserRepository
{
    public int UpsertCount { get; private set; }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task DeleteAsync(UserEntity entity, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyDictionary<string, int>> GetLanguageCodesAsync(
        CancellationToken cancellationToken
    ) => Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int>());

    public Task<UserEntity> InsertAsync(
        UserEntity entity,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(entity);

    public Task<UserEntity> UpdateAsync(
        UserEntity entity,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(entity);

    public Task<UserEntity> UpsertAsync(User user, bool isDm, CancellationToken cancellationToken)
    {
        this.UpsertCount++;
        return Task.FromResult(
            new UserEntity(user.Id, user.FirstName) { LanguageCode = user.LanguageCode }
        );
    }
}

sealed class FakeChatRepository : IChatRepository
{
    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task DeleteAsync(ChatEntity entity, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<ChatEntity> InsertAsync(
        ChatEntity entity,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(entity);

    public Task<ChatEntity> UpdateAsync(
        ChatEntity entity,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(entity);

    public Task<ChatEntity> UpsertFromMessageAsync(
        Message message,
        CancellationToken cancellationToken
    ) => Task.FromResult(new ChatEntity(message.Chat.Id, message.Chat.Title ?? "Group"));
}

sealed class FakeMediaUrlGenerator : IMediaUrlGenerator
{
    public Task<string> GenerateAsync(MediaTarget target, CancellationToken cancellationToken) =>
        Task.FromResult("https://example.com/image.jpg");

    public Task<string> GenerateSafeAsync(
        MediaTarget target,
        CancellationToken cancellationToken
    ) => Task.FromResult("https://example.com/safe.jpg");
}

sealed class FakeSauceNAOClient : ISauceNAOClient
{
    public Task<bool> IsPremiumAsync(
        string apikey,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(true);

    public Task<IEnumerable<Sauce>> SearchByUrlAsync(
        string url,
        string apiKey,
        CancellationToken cancellationToken = default
    ) => Task.FromResult<IEnumerable<Sauce>>([]);
}

sealed class FakeUpdateHandlerPool : IUpdateHandlerPool
{
    public ConcurrentQueue<Update> Updates { get; } = new();

    public void QueueUpdate(Update update) => this.Updates.Enqueue(update);
}

sealed class FakeAnticheatService(bool shouldBlock = false) : IAnticheatService
{
    public int CallCount { get; private set; }

    public Task<bool> TryBlockAsync(
        Message requestMessage,
        Message mediaMessage,
        CancellationToken cancellationToken = default
    )
    {
        this.CallCount++;
        return Task.FromResult(shouldBlock);
    }
}

sealed class FakeAnticheatBotRepository(IEnumerable<AnticheatBot>? initial = null)
    : IAnticheatBotRepository
{
    public List<AnticheatBot> Bots { get; } = [.. (initial ?? [])];
    public int UpdateCount { get; private set; }

    public Task<int> ClearGroupAsync(int groupId, CancellationToken cancellationToken = default)
    {
        var removed = this.Bots.RemoveAll(b => b.GroupId == groupId);
        return Task.FromResult(removed);
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(this.Bots.Count);

    public Task DeleteAsync(AnticheatBot entity, CancellationToken cancellationToken = default)
    {
        this.Bots.Remove(entity);
        return Task.CompletedTask;
    }

    public Task<AnticheatBot?> FindAsync(
        int groupId,
        long? botUserId,
        string? botUsername,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = string.IsNullOrWhiteSpace(botUsername)
            ? null
            : botUsername.Trim().TrimStart('@').ToLowerInvariant();
        var match = this.Bots.FirstOrDefault(b =>
            b.GroupId == groupId
            && (
                (botUserId != null && b.BotUserId == botUserId)
                || (normalized != null && b.BotUsername == normalized)
            )
        );
        return Task.FromResult(match);
    }

    public Task<IReadOnlyList<AnticheatBot>> GetByGroupIdAsync(
        int groupId,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromResult<IReadOnlyList<AnticheatBot>>(
            this.Bots.Where(b => b.GroupId == groupId).OrderBy(b => b.BotUsername).ToList()
        );

    public Task<AnticheatBot> InsertAsync(
        AnticheatBot entity,
        CancellationToken cancellationToken = default
    )
    {
        this.Bots.Add(entity);
        return Task.FromResult(entity);
    }

    public Task<AnticheatBot> UpdateAsync(
        AnticheatBot entity,
        CancellationToken cancellationToken = default
    )
    {
        this.UpdateCount++;
        return Task.FromResult(entity);
    }
}
