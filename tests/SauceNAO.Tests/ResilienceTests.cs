// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using SauceNAO.App;
using SauceNAO.Core.Configuration;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Infrastructure.Data;
using SauceNAO.Infrastructure.Data.Repositories;
using SauceNAO.Infrastructure.Http;
using SauceNAO.Tests.TestDoubles;

namespace SauceNAO.Tests;

public class ResilienceTests
{
    private sealed class CountingAnticheatRepository(FakeAnticheatBotRepository inner)
        : IAnticheatBotRepository
    {
        public int GetByGroupCalls { get; private set; }

        public Task<IReadOnlyList<AnticheatBot>> GetByGroupIdAsync(
            int groupId,
            CancellationToken cancellationToken = default
        )
        {
            this.GetByGroupCalls++;
            return inner.GetByGroupIdAsync(groupId, cancellationToken);
        }

        public Task<AnticheatBot?> FindAsync(
            int groupId,
            long? botUserId,
            string? botUsername,
            CancellationToken cancellationToken = default
        ) => inner.FindAsync(groupId, botUserId, botUsername, cancellationToken);

        public Task<int> ClearGroupAsync(
            int groupId,
            CancellationToken cancellationToken = default
        ) => inner.ClearGroupAsync(groupId, cancellationToken);

        public Task<AnticheatBot> InsertAsync(
            AnticheatBot entity,
            CancellationToken cancellationToken = default
        ) => inner.InsertAsync(entity, cancellationToken);

        public Task<AnticheatBot> UpdateAsync(
            AnticheatBot entity,
            CancellationToken cancellationToken = default
        ) => inner.UpdateAsync(entity, cancellationToken);

        public Task DeleteAsync(
            AnticheatBot entity,
            CancellationToken cancellationToken = default
        ) => inner.DeleteAsync(entity, cancellationToken);

        public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
            inner.CountAsync(cancellationToken);
    }

    private sealed class ThrowingDistributedCache : IDistributedCache
    {
        public byte[]? Get(string key) => throw new InvalidOperationException("Cache offline");

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) =>
            throw new InvalidOperationException("Cache offline");

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) =>
            throw new InvalidOperationException("Cache offline");

        public Task SetAsync(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options,
            CancellationToken token = default
        ) => throw new InvalidOperationException("Cache offline");

        public void Refresh(string key) => throw new InvalidOperationException("Cache offline");

        public Task RefreshAsync(string key, CancellationToken token = default) =>
            throw new InvalidOperationException("Cache offline");

        public void Remove(string key) => throw new InvalidOperationException("Cache offline");

        public Task RemoveAsync(string key, CancellationToken token = default) =>
            throw new InvalidOperationException("Cache offline");
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> handler
    ) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            this.Attempts++;
            return handler(request, this.Attempts, cancellationToken);
        }
    }

    [Test]
    public async Task ConfigurationValidators_RejectInvalidValues_AndAcceptValidConfig()
    {
        var botValidator = new BotConfigurationValidator();
        var appValidator = new AppConfigurationValidator();

        // Missing BotToken fails
        var missingToken = botValidator.Validate(null, new BotConfiguration { BotToken = "   " });
        await Assert.That(missingToken.Failed).IsTrue();

        // Invalid URLs fail
        var badBotUrls = botValidator.Validate(
            null,
            new BotConfiguration
            {
                BotToken = "123:abc",
                WebhookUrl = "not-a-url",
                ServerAddress = "ftp://example.com",
            }
        );
        await Assert.That(badBotUrls.Failed).IsTrue();
        await Assert.That(badBotUrls.Failures!.Count()).IsEqualTo(2);

        var badAppUrls = appValidator.Validate(
            null,
            new AppConfiguration
            {
                ApplicationUrl = "/relative/path",
                SupportChatInvitationLink = "invalid",
            }
        );
        await Assert.That(badAppUrls.Failed).IsTrue();
        await Assert.That(badAppUrls.Failures!.Count()).IsEqualTo(2);

        // Valid configs succeed
        var validBot = botValidator.Validate(
            null,
            new BotConfiguration
            {
                BotToken = "123:abc",
                WebhookUrl = "https://bot.example.com",
                ServerAddress = "http://local-bot-api:8081",
            }
        );
        await Assert.That(validBot.Succeeded).IsTrue();

        var validApp = appValidator.Validate(
            null,
            new AppConfiguration
            {
                ApplicationUrl = "https://bot.example.com",
                SupportChatInvitationLink = "https://t.me/example",
            }
        );
        await Assert.That(validApp.Succeeded).IsTrue();
    }

    [Test]
    public async Task DatabaseHealthCheck_ReportsHealthyForReachableDb_AndUnhealthyForBrokenDb()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var healthyOptions = new DbContextOptionsBuilder<SnaoDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var healthyContext = new SnaoDbContext(healthyOptions);

        var healthyCheck = new DatabaseHealthCheck(healthyContext);
        var healthyResult = await healthyCheck.CheckHealthAsync(new HealthCheckContext());
        await Assert.That(healthyResult.Status).IsEqualTo(HealthStatus.Healthy);

        var brokenOptions = new DbContextOptionsBuilder<SnaoDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=nope;Timeout=1")
            .Options;
        await using var brokenContext = new SnaoDbContext(brokenOptions);

        var brokenCheck = new DatabaseHealthCheck(brokenContext);
        var brokenResult = await brokenCheck.CheckHealthAsync(new HealthCheckContext());
        await Assert.That(brokenResult.Status).IsEqualTo(HealthStatus.Unhealthy);
    }

    [Test]
    public async Task CachedAnticheatBotRepository_CachesLookups_InvalidatesOnWrite_AndFailsOpen()
    {
        var fakeRepo = new FakeAnticheatBotRepository([
            new AnticheatBot("waifubot") { Id = 1, GroupId = 42 },
        ]);
        var countingRepo = new CountingAnticheatRepository(fakeRepo);
        var cache = new InMemoryDistributedCache();
        var cachedRepo = new CachedAnticheatBotRepository(
            countingRepo,
            cache,
            NullLogger<CachedAnticheatBotRepository>.Instance
        );

        // Repeated lookups only hit inner repository once
        var first = await cachedRepo.FindAsync(42, null, "@WaifuBot");
        var second = await cachedRepo.FindAsync(42, null, "waifubot");
        var miss = await cachedRepo.FindAsync(42, null, "otherbot");
        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsNotNull();
        await Assert.That(miss).IsNull();
        await Assert.That(countingRepo.GetByGroupCalls).IsEqualTo(1);

        // Insert invalidates cache
        await cachedRepo.InsertAsync(new AnticheatBot("quizbot") { Id = 2, GroupId = 42 });
        var afterInsert = await cachedRepo.FindAsync(42, null, "quizbot");
        await Assert.That(afterInsert).IsNotNull();
        await Assert.That(countingRepo.GetByGroupCalls).IsEqualTo(2);

        // Update invalidates cache
        afterInsert!.BotUserId = 777;
        await cachedRepo.UpdateAsync(afterInsert);
        var byUserId = await cachedRepo.FindAsync(42, 777, null);
        await Assert.That(byUserId).IsNotNull();
        await Assert.That(countingRepo.GetByGroupCalls).IsEqualTo(3);

        // Delete invalidates cache
        await cachedRepo.DeleteAsync(byUserId!);
        var afterDelete = await cachedRepo.FindAsync(42, 777, "quizbot");
        await Assert.That(afterDelete).IsNull();
        await Assert.That(countingRepo.GetByGroupCalls).IsEqualTo(4);

        // ClearGroup invalidates cache
        await cachedRepo.ClearGroupAsync(42);
        var afterClear = await cachedRepo.FindAsync(42, null, "waifubot");
        await Assert.That(afterClear).IsNull();
        await Assert.That(countingRepo.GetByGroupCalls).IsEqualTo(5);

        // Empty list is also cached
        var emptyAgain = await cachedRepo.FindAsync(42, null, "waifubot");
        await Assert.That(emptyAgain).IsNull();
        await Assert.That(countingRepo.GetByGroupCalls).IsEqualTo(5);

        // Broken cache fails open to inner repository
        var resilientRepo = new CachedAnticheatBotRepository(
            countingRepo,
            new ThrowingDistributedCache(),
            NullLogger<CachedAnticheatBotRepository>.Instance
        );
        var fallback = await resilientRepo.GetByGroupIdAsync(42);
        await Assert.That(fallback.Count).IsEqualTo(0);
        await Assert.That(countingRepo.GetByGroupCalls).IsEqualTo(6);
    }

    [Test]
    public async Task TransientHttpRetryHandler_RetriesTransientErrors_AndSkips429AndPost()
    {
        // 1. Retries 503 and HttpRequestException, then succeeds
        var flakyStub = new StubHttpMessageHandler(
            (_, attempt, _) =>
            {
                if (attempt == 1)
                {
                    return Task.FromResult(
                        new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    );
                }
                if (attempt == 2)
                {
                    throw new HttpRequestException("Simulated transient socket error");
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }
        );
        using var flakyClient = new HttpClient(
            new TransientHttpRetryHandler(maxRetries: 2, baseDelay: TimeSpan.Zero)
            {
                InnerHandler = flakyStub,
            }
        );
        using var okResponse = await flakyClient.GetAsync("https://example.test/search");
        await Assert.That(okResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(flakyStub.Attempts).IsEqualTo(3);

        // 2. Does NOT retry 429 TooManyRequests
        var rateLimitedStub = new StubHttpMessageHandler(
            (_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests))
        );
        using var rateLimitedClient = new HttpClient(
            new TransientHttpRetryHandler(maxRetries: 2, baseDelay: TimeSpan.Zero)
            {
                InnerHandler = rateLimitedStub,
            }
        );
        using var rateLimitedResponse = await rateLimitedClient.GetAsync("https://example.test/");
        await Assert.That(rateLimitedResponse.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
        await Assert.That(rateLimitedStub.Attempts).IsEqualTo(1);

        // 3. Does NOT retry POST even on 503
        var postStub = new StubHttpMessageHandler(
            (_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))
        );
        using var postClient = new HttpClient(
            new TransientHttpRetryHandler(maxRetries: 2, baseDelay: TimeSpan.Zero)
            {
                InnerHandler = postStub,
            }
        );
        using var postResponse = await postClient.PostAsync(
            "https://example.test/",
            new StringContent("{}")
        );
        await Assert.That(postResponse.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        await Assert.That(postStub.Attempts).IsEqualTo(1);
    }
}
