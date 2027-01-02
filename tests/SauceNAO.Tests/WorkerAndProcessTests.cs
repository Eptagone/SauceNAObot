// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SauceNAO.App.Services;
using SauceNAO.App.Services.Media;
using SauceNAO.App.Workers;
using SauceNAO.Core.Configuration;
using SauceNAO.Core.Exceptions;
using SauceNAO.Tests.TestDoubles;
using Telegram.BotAPI;
using Telegram.BotAPI.GettingUpdates;

namespace SauceNAO.Tests;

public class WorkerAndProcessTests
{
    [Test]
    public async Task LongPollingWorker_DoesNotPoll_WhenWebhookUrlAndSecretTokenAreSet()
    {
        var botClient = new FakeTelegramBotClient();
        var services = new ServiceCollection();
        services.AddScoped<ITelegramBotClient>(_ => botClient);
        using var provider = services.BuildServiceProvider();

        var worker = new LongPollingWorker(
            Options.Create(new AppConfiguration { ApplicationUrl = null }),
            Options.Create(
                new BotConfiguration
                {
                    BotToken = "test-token",
                    WebhookUrl = "https://bot.example.com",
                    SecretToken = "secret",
                }
            ),
            provider,
            new FakeUpdateHandlerPool(),
            NullLogger<LongPollingWorker>.Instance
        );

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(50);
        await worker.StopAsync(CancellationToken.None);

        await Assert.That(botClient.Calls.Count).IsEqualTo(0);
    }

    [Test]
    public async Task LongPollingWorker_PreservesOffsetAcrossEmptyPolls()
    {
        var offsetsSeen = new List<int?>();
        var reachedThirdPoll = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var pollCount = 0;

        var botClient = new FakeTelegramBotClient
        {
            OnCallAsync = (method, args, ct) =>
            {
                if (method == MethodNames.GetUpdates)
                {
                    var call = new BotCall(method, args);
                    int? offset =
                        call.ArgsJson.TryGetProperty("offset", out var prop)
                        && prop.ValueKind == System.Text.Json.JsonValueKind.Number
                            ? prop.GetInt32()
                            : null;
                    offsetsSeen.Add(offset);
                    pollCount++;

                    if (pollCount == 1)
                    {
                        return Task.FromResult<object?>(new[] { new Update { UpdateId = 100 } });
                    }
                    if (pollCount == 2)
                    {
                        return Task.FromResult<object?>(Array.Empty<Update>());
                    }

                    reachedThirdPoll.TrySetResult();
                    return Task.Delay(Timeout.Infinite, ct)
                        .ContinueWith<object?>(_ => Array.Empty<Update>());
                }

                return Task.FromResult<object?>(null);
            },
        };

        var services = new ServiceCollection();
        services.AddScoped<ITelegramBotClient>(_ => botClient);
        using var provider = services.BuildServiceProvider();

        var pool = new FakeUpdateHandlerPool();
        var worker = new LongPollingWorker(
            Options.Create(new AppConfiguration()),
            Options.Create(new BotConfiguration { BotToken = "test-token" }),
            provider,
            pool,
            NullLogger<LongPollingWorker>.Instance
        );

        await worker.StartAsync(CancellationToken.None);
        await reachedThirdPoll.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        await Assert.That(pool.Updates.Count).IsEqualTo(1);
        await Assert.That(offsetsSeen.Count).IsGreaterThanOrEqualTo(3);
        await Assert.That(offsetsSeen[0]).IsNull();
        await Assert.That(offsetsSeen[1]).IsEqualTo(101);
        await Assert.That(offsetsSeen[2]).IsEqualTo(101);
    }

    [Test]
    public async Task FrameExtractor_ThrowsFFmpegException_WhenBinaryDoesNotExist()
    {
        var extractor = new FrameExtractor(
            Options.Create(new FilesConfiguration { FFmpegPath = "nonexistent-ffmpeg-binary-xyz" })
        );

        await Assert
            .That(() => extractor.ExtractAsync("in.mp4", "out.jpg", CancellationToken.None))
            .Throws<FFmpegException>();
    }

    [Test]
    public async Task FrameExtractor_ThrowsFFmpegException_WhenProcessExitsWithNonZeroCode()
    {
        // Invoke git with invalid -i flag: writes error strictly to stderr and exits non-zero.
        var extractor = new FrameExtractor(
            Options.Create(new FilesConfiguration { FFmpegPath = "git" })
        );

        var ex = await Assert
            .That(() => extractor.ExtractAsync("in.mp4", "out.jpg", CancellationToken.None))
            .Throws<FFmpegException>();
        await Assert.That(ex!.Message).DoesNotContain("Failed to start FFmpeg");
    }
}
