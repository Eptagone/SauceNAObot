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

    [Test]
    public async Task SearchByUrlAsync_DeserializesStringNumbersWithBuiltInJsonNumberHandling()
    {
        const string payload = """
            {
              "header": {
                "user_id": "42",
                "account_type": "2",
                "short_limit": "20",
                "long_limit": "300",
                "long_remaining": 299,
                "short_remaining": 19,
                "status": 0
              },
              "results": [
                {
                  "header": {
                    "similarity": "91.52",
                    "thumbnail": "https://img.example/thumb.jpg",
                    "index_id": 5,
                    "index_name": "Index #5: pixiv Images"
                  },
                  "data": {
                    "title": "Moonlight",
                    "author": "Artist",
                    "md_id": null,
                    "da_id": "12345",
                    "ext_urls": ["https://www.pixiv.net/artworks/99"]
                  }
                }
              ]
            }
            """;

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
        var client = new SauceNAOClient(httpClient, new InMemoryDistributedCache());

        var results = (
            await client.SearchByUrlAsync("https://example.com/img.png", "key")
        ).ToList();
        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Similarity).IsEqualTo(91.52f);
        await Assert.That(results[0].Title).IsEqualTo("Moonlight");
        await Assert.That(results[0].Author).IsEqualTo("Artist");
    }
}
