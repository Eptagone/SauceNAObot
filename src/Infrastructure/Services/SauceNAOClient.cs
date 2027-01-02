// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Web;
using Microsoft.Extensions.Caching.Distributed;
using SauceNAO.Core.Exceptions.Sauce;
using SauceNAO.Core.Models;
using SauceNAO.Core.Services;
using SauceNAO.Infrastructure.API;
using SauceNAO.Infrastructure.API.Types;

namespace SauceNAO.Infrastructure.Services;

/// <summary>
/// Provides functionality to retrieve media information from the SauceNAO API.
/// </summary>
class SauceNAOClient(HttpClient httpClient, IDistributedCache cache) : ISauceNAOClient
{
    internal const string SAUCENAO_ENDPOINT = "https://saucenao.com/";
    private const string SAUCENAO_BANNER_URL = "https://saucenao.com/images/static/banner.gif";
    private static readonly JsonSerializerOptions jsonSerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    /// <inheritdoc/>
    public async Task<IEnumerable<Sauce>> SearchByUrlAsync(
        string url,
        string apiKey,
        CancellationToken cancellationToken = default
    )
    {
        var resultPayload = await this.SendSearchRequestAsync(
            url,
            new(OutputType.JsonApi, apiKey),
            cancellationToken
        );
        if (resultPayload.Results is null)
        {
            throw new SauceNAOException("No results found");
        }

        return resultPayload.Results.Select(result =>
        {
            var urls = new List<string>();
            var title = result.Data.Title;
            if (result.Data.ExtUrls is not null)
            {
                urls.AddRange(result.Data.ExtUrls);
            }
            if (result.Data.Source is not null)
            {
                if (result.Data.Source.StartsWith("http"))
                {
                    urls.Add(result.Data.Source);
                }
                else
                {
                    title ??= result.Data.Source;
                }
            }
            return new Sauce()
            {
                Similarity = result.Header.Similarity,
                Title = title,
                Author = result.Data.Author,
                Characters = result.Data.Characters,
                Material = result.Data.Material,
                Part = result.Data.Part,
                Year = result.Data.Year,
                EstimationTime = result.Data.EstTime,
                Links = urls,
            };
        });
    }

    /// <inheritdoc/>
    public async Task<bool> IsPremiumAsync(
        string apikey,
        CancellationToken cancellationToken = default
    )
    {
        var keyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apikey)));
        var cacheKey = $"snao_client/apikey-is-premium/{keyHash}";
        try
        {
            var item = await cache.GetAsync(cacheKey, cancellationToken);
            if (item is { Length: > 0 })
            {
                return item[0] == 1;
            }

            var response = await this.SendSearchRequestAsync(
                SAUCENAO_BANNER_URL,
                new SearchOptions(OutputType.JsonApi, apikey),
                cancellationToken
            );
            var isPremium = response.Header.AccountType == 2;
            await cache.SetAsync(
                cacheKey,
                [isPremium ? (byte)1 : (byte)0],
                new() { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30) },
                cancellationToken
            );

            return isPremium;
        }
        catch (SauceNAOException)
        {
            throw;
        }
        catch (Exception exp)
        {
            throw new SauceNAOException(innerException: exp);
        }
    }

    private async Task<SnaoApiResponse> SendSearchRequestAsync(
        string url,
        SearchOptions options,
        CancellationToken cancellationToken
    )
    {
        var parameters = HttpUtility.ParseQueryString(string.Empty);
        parameters["url"] = url;
        parameters["output_type"] = options.OutputType.ToString("d");
        parameters["api_key"] = options.Apikey;

        if (options.TestMode is not null)
        {
            parameters["testmode"] = options.TestMode.Value ? "1" : "0";
        }
        if (!string.IsNullOrEmpty(options.Dbmask))
        {
            parameters["dbmask"] = options.Dbmask;
        }
        if (!string.IsNullOrEmpty(options.Dbmaski))
        {
            parameters["dbmaski"] = options.Dbmaski;
        }
        if (options.Db is not null)
        {
            parameters["db"] = options.Db.ToString();
        }
        if (options.Numres is not null)
        {
            parameters["numres"] = options.Numres.ToString();
        }
        if (options.Dedupe is not null)
        {
            parameters["dedupe"] = options.Dedupe.Value.ToString("d");
        }
        if (options.Hide is not null)
        {
            parameters["hide"] = options.Hide.Value.ToString("d");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, $"search.php?{parameters}");

        try
        {
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken
            );
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await DeserializeAsync(stream, cancellationToken);
        }
        catch (HttpRequestException exp)
        {
            if (exp.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new SearchLimitReachedException(exp);
            }
            if (
                exp.StatusCode == HttpStatusCode.Unauthorized
                || exp.StatusCode == HttpStatusCode.Forbidden
            )
            {
                throw new InvalidApiKeyException(exp);
            }

            throw new SauceNAOException(
                $"The SauceNAO API returned an error ({exp.StatusCode}): {exp.Message}",
                innerException: exp
            );
        }
        catch (SauceNAOException)
        {
            throw;
        }
        catch (Exception exp)
        {
            throw new SauceNAOException(innerException: exp);
        }
    }

    private static async Task<SnaoApiResponse> DeserializeAsync(
        Stream stream,
        CancellationToken cancellationToken
    )
    {
        var payload =
            await JsonSerializer.DeserializeAsync<SnaoApiResponse>(
                stream,
                jsonSerializerOptions,
                cancellationToken
            ) ?? throw new SauceNAOException("Could not deserialize SauceNAO response.");
        return payload;
    }
}
