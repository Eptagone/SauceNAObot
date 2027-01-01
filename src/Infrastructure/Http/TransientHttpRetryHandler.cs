// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Net;

namespace SauceNAO.Infrastructure.Http;

/// <summary>
/// Retries idempotent HTTP requests (GET/HEAD without a request body) on transient network errors,
/// per-request timeouts, 408 Request Timeout, and 5xx server errors with exponential backoff.
/// Does not retry 429 Too Many Requests or other 4xx responses.
/// </summary>
public sealed class TransientHttpRetryHandler(int maxRetries = 2, TimeSpan? baseDelay = null)
    : DelegatingHandler
{
    private readonly TimeSpan baseDelay = baseDelay ?? TimeSpan.FromMilliseconds(250);

    public TransientHttpRetryHandler()
        : this(2, null) { }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        if (!IsIdempotentWithoutBody(request) || maxRetries <= 0)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        for (var attempt = 0; ; attempt++)
        {
            using var attemptRequest = attempt == 0 ? null : CloneRequest(request);
            var currentRequest = attemptRequest ?? request;

            try
            {
                var response = await base.SendAsync(currentRequest, cancellationToken);
                if (!IsTransientStatusCode(response.StatusCode) || attempt >= maxRetries)
                {
                    return response;
                }

                response.Dispose();
            }
            catch (HttpRequestException) when (attempt < maxRetries)
            {
                // Retry on transient transport errors.
            }
            catch (TaskCanceledException)
                when (!cancellationToken.IsCancellationRequested && attempt < maxRetries)
            {
                // Retry on inner HTTP timeout when caller has not cancelled.
            }

            var delay = TimeSpan.FromTicks(this.baseDelay.Ticks * (1L << attempt));
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken);
            }
        }
    }

    private static bool IsIdempotentWithoutBody(HttpRequestMessage request) =>
        request.Content is null
        && (request.Method == HttpMethod.Get || request.Method == HttpMethod.Head);

    private static bool IsTransientStatusCode(HttpStatusCode statusCode) =>
        statusCode == HttpStatusCode.RequestTimeout || (int)statusCode >= 500;

    private static HttpRequestMessage CloneRequest(HttpRequestMessage source)
    {
        var clone = new HttpRequestMessage(source.Method, source.RequestUri)
        {
            Version = source.Version,
            VersionPolicy = source.VersionPolicy,
        };

        foreach (var header in source.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var option in source.Options)
        {
            clone.Options.TryAdd(option.Key, option.Value);
        }

        return clone;
    }
}
