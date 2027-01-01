// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Net;
using System.Text;
using SauceNAO.Infrastructure.Services;
using SauceNAO.Tests.TestDoubles;

namespace SauceNAO.Tests;

public class SauceNAOClientTests
{
    private static string BuildResponseJson(string accountType) =>
        $$"""
            {
              "header": {
                "user_id": "1",
                "account_type": "{{accountType}}",
                "short_limit": "20",
                "long_limit": "300",
                "long_remaining": 299,
                "short_remaining": 19,
                "status": 0,
                "results_requested": 6,
                "index": {},
                "search_depth": "128",
                "minimum_similarity": 50.0,
                "query_image_display": "banner.gif",
                "query_image": "banner.gif",
                "results_returned": 0
              },
              "results": []
            }
            """;

    [Test]
    [Arguments("2", true)]
    [Arguments("1", false)]
    public async Task IsPremiumAsync_CachesResultWithoutCorruptingStreamOrExposingApiKey(
        string accountType,
        bool expectedPremium
    )
    {
        var secretApiKey = $"super-secret-saucenao-key-{accountType}";
        var payload = BuildResponseJson(accountType);
        var handler = new StubHttpMessageHandler(
            (_, _) =>
                Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(payload, Encoding.UTF8, "application/json"),
                    }
                )
        );
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri(SauceNAOClient.SAUCENAO_ENDPOINT),
        };
        var cache = new InMemoryDistributedCache();
        var client = new SauceNAOClient(httpClient, cache);

        var first = await client.IsPremiumAsync(secretApiKey);
        var second = await client.IsPremiumAsync(secretApiKey);

        await Assert.That(first).IsEqualTo(expectedPremium);
        await Assert.That(second).IsEqualTo(expectedPremium);
        await Assert.That(handler.RequestCount).IsEqualTo(1);
        await Assert.That(cache.Keys.Count).IsEqualTo(1);
        await Assert.That(cache.Keys.Single()).DoesNotContain(secretApiKey);
    }
}
