// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.Core.Data;

namespace SauceNAO.App.Workers;

/// <summary>
/// Periodically prunes expired user search records (older than 1 month) and unreferenced cached
/// media results (older than 2 months with no remaining search history references).
/// </summary>
sealed partial class HistoryCleanupWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<HistoryCleanupWorker> logger
) : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(24);
    private const int SearchHistoryRetentionMonths = 1;
    private const int UnreferencedMediaRetentionMonths = 2;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        await this.RunCleanupSafelyAsync(stoppingToken);

        using var timer = new PeriodicTimer(CleanupInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await this.RunCleanupSafelyAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    internal async Task<(int DeletedSearchRecords, int DeletedMediaFiles)> CleanupOnceAsync(
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default
    )
    {
        using var scope = scopeFactory.CreateScope();
        var searchHistory = scope.ServiceProvider.GetRequiredService<ISearchHistoryRepository>();
        var mediaRepository = scope.ServiceProvider.GetRequiredService<IMediaFileRepository>();

        var searchCutoff = utcNow.AddMonths(-SearchHistoryRetentionMonths);
        var mediaCutoff = utcNow.AddMonths(-UnreferencedMediaRetentionMonths);

        var deletedRecords = await searchHistory.DeleteOlderThanAsync(
            searchCutoff,
            cancellationToken
        );
        var deletedMedia = await mediaRepository.DeleteUnreferencedOlderThanAsync(
            mediaCutoff,
            cancellationToken
        );

        if (deletedRecords > 0 || deletedMedia > 0)
        {
            LogCleanupCompleted(logger, deletedRecords, deletedMedia);
        }

        return (deletedRecords, deletedMedia);
    }

    private async Task RunCleanupSafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            await this.CleanupOnceAsync(DateTimeOffset.UtcNow, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            LogCleanupFailed(logger, ex);
        }
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Information,
        Message = "Cleaned up {DeletedSearchRecords} expired search record(s) and {DeletedMediaFiles} unreferenced media file(s)."
    )]
    private static partial void LogCleanupCompleted(
        ILogger logger,
        int deletedSearchRecords,
        int deletedMediaFiles
    );

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Error,
        Message = "Periodic history and media cleanup failed."
    )]
    private static partial void LogCleanupFailed(ILogger logger, Exception ex);
}
