// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Extensions.Options;
using SauceNAO.Core.Configuration;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.GettingUpdates;

namespace SauceNAO.App.Workers;

class LongPollingWorker(
    IOptions<AppConfiguration> appOptions,
    IOptions<BotConfiguration> botOptions,
    IServiceProvider serviceProvider,
    IUpdateHandlerPool updatePool,
    ILogger<LongPollingWorker> logger
) : BackgroundService
{
    private readonly bool useLongPolling =
        string.IsNullOrEmpty(botOptions.Value.WebhookUrl ?? appOptions.Value.ApplicationUrl)
        || string.IsNullOrEmpty(botOptions.Value.SecretToken);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!this.useLongPolling)
        {
            return;
        }

        using var scope = serviceProvider.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<ITelegramBotClient>();

        int? offset = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var updates = await client.GetUpdatesAsync(
                    offset,
                    timeout: 30,
                    cancellationToken: stoppingToken
                );

                foreach (var update in updates)
                {
                    updatePool.QueueUpdate(update);
                    if (offset is null || update.UpdateId >= offset)
                    {
                        offset = update.UpdateId + 1;
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                logger.LogLongPollingFailed(e);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }
}
