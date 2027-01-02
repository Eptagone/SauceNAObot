// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Reflection;
using Microsoft.Extensions.Options;
using SauceNAO.App.Controllers;
using SauceNAO.Core.Configuration;
using SauceNAO.Core.Exceptions;
using SauceNAO.Core.Models;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Extensions;
using TelegramFile = Telegram.BotAPI.AvailableTypes.File;

namespace SauceNAO.App.Services.Media;

sealed class MediaUrlGenerator(
    IOptions<AppConfiguration> appOptions,
    IOptions<BotConfiguration> botOptions,
    ITelegramBotClient client,
    IFrameExtractor frameExtractor,
    IHttpClientFactory httpClientFactory,
    LinkGenerator links
) : IMediaUrlGenerator
{
    private readonly Dictionary<string, TelegramFile> files = [];

    public async Task<string> GenerateAsync(MediaTarget target, CancellationToken cancellationToken)
    {
        // Use the Telegram API download method if no custom server is set
        if (string.IsNullOrEmpty(botOptions.Value.ServerAddress))
        {
            var file = await this.GetFileAsync(
                target.Media.ThumbnailFileId ?? target.Media.FileId,
                cancellationToken
            );

            return client.BuildFileDownloadLink(file)!;
        }

        // Otherwise, use a safe URL
        return await this.GenerateSafeAsync(target, cancellationToken);
    }

    public async Task<string> GenerateSafeAsync(
        MediaTarget target,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrEmpty(appOptions.Value.ApplicationUrl))
        {
            throw new MissingApplicationUrlException(target.Message);
        }

        var applicationUrl = new Uri(appOptions.Value.ApplicationUrl);
        var hostString =
            (applicationUrl.Scheme == "https" && applicationUrl.Port == 443)
            || (applicationUrl.Scheme == "http" && applicationUrl.Port == 80)
                ? new HostString(applicationUrl.Host)
                : new HostString(applicationUrl.Host, applicationUrl.Port);
        var targetFileId = target.Media.ThumbnailFileId ?? target.Media.FileId;
        var file = await this.GetFileAsync(targetFileId, cancellationToken);

        var tempFolderPath = Path.Join(
            Path.GetTempPath(),
            Assembly.GetExecutingAssembly().GetName().Name
        );
        string? safeUrl;

        // If the file is a video, download the first frame
        if (
            target.Media.MimeType?.StartsWith("video/") is true
            && targetFileId == target.Media.FileId
        )
        {
            var fileName = $"{target.Media.FileUniqueId}.jpg";
            Directory.CreateDirectory(tempFolderPath);

            var outputPath = Path.Join(tempFolderPath, fileName);
            if (!System.IO.File.Exists(outputPath))
            {
                var ext = Path.GetExtension(file.FilePath);
                var inputFileName = Path.Join(tempFolderPath, $"{target.Media.FileId}{ext}");
                if (!System.IO.File.Exists(inputFileName))
                {
                    var downloadUrl = client.BuildFileDownloadLink(file)!;
                    await this.DownloadAtomicallyAsync(
                        downloadUrl,
                        inputFileName,
                        target.Message,
                        cancellationToken
                    );
                }

                var stagingOutput = Path.Join(
                    tempFolderPath,
                    $"{target.Media.FileUniqueId}.{Guid.NewGuid():N}.jpg"
                );
                try
                {
                    await frameExtractor.ExtractAsync(
                        inputFileName,
                        stagingOutput,
                        cancellationToken
                    );
                    System.IO.File.Move(stagingOutput, outputPath, overwrite: true);
                }
                finally
                {
                    TryDeleteFile(stagingOutput);
                }
            }

            safeUrl = this.BuildActionUrl(
                nameof(TemporalFileController.GetTemporalFile),
                fileName,
                applicationUrl,
                hostString
            );
        }
        // If no custom API server is set, download the file to the temp folder
        else if (string.IsNullOrEmpty(botOptions.Value.ServerAddress))
        {
            var fileExt = Path.GetExtension(file.FilePath);
            var fileName = $"{target.Media.FileUniqueId}{fileExt}";
            Directory.CreateDirectory(tempFolderPath);

            var output = Path.Join(tempFolderPath, fileName);
            if (!System.IO.File.Exists(output))
            {
                var downloadUrl = client.BuildFileDownloadLink(file)!;
                await this.DownloadAtomicallyAsync(
                    downloadUrl,
                    output,
                    target.Message,
                    cancellationToken
                );
            }

            safeUrl = this.BuildActionUrl(
                nameof(TemporalFileController.GetTemporalFile),
                fileName,
                applicationUrl,
                hostString
            );
        }
        else
        {
            var fileName = file
                .FilePath?.Split(botOptions.Value.BotToken)
                .Last(x => !string.IsNullOrEmpty(x))
                .Replace(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .TrimStart(Path.AltDirectorySeparatorChar);
            safeUrl = this.BuildActionUrl(
                nameof(TemporalFileController.GetFile),
                fileName,
                applicationUrl,
                hostString
            );
        }

        safeUrl = safeUrl?.Replace("%2F", Path.AltDirectorySeparatorChar.ToString());
        return safeUrl ?? throw new InvalidOperationException("Failed to generate safe media url.");
    }

    private string? BuildActionUrl(
        string actionName,
        string? fileName,
        Uri applicationUrl,
        HostString hostString
    ) =>
        links.GetUriByAction(
            actionName,
            nameof(TemporalFileController).Replace("Controller", string.Empty),
            new { fileName },
            applicationUrl.Scheme,
            hostString,
            new PathString(applicationUrl.PathAndQuery),
            new FragmentString(applicationUrl.Fragment)
        );

    private async Task DownloadAtomicallyAsync(
        string downloadUrl,
        string destinationPath,
        Message message,
        CancellationToken cancellationToken
    )
    {
        var stagingPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp";
        var httpClient = httpClientFactory.CreateClient(nameof(MediaUrlGenerator));
        try
        {
            await using var stream = await httpClient.GetStreamAsync(
                downloadUrl,
                cancellationToken
            );
            await using (var fileStream = System.IO.File.Create(stagingPath))
            {
                await stream.CopyToAsync(fileStream, cancellationToken);
            }
            System.IO.File.Move(stagingPath, destinationPath, overwrite: true);
        }
        catch (Exception exp)
        {
            TryDeleteFile(stagingPath);
            throw new DownloadFailedException(message, downloadUrl, exp);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (System.IO.File.Exists(path))
            {
                System.IO.File.Delete(path);
            }
        }
        catch
        {
            // Ignore best-effort cleanup errors.
        }
    }

    private async Task<TelegramFile> GetFileAsync(
        string fileId,
        CancellationToken cancellationToken
    )
    {
        if (this.files.TryGetValue(fileId, out TelegramFile? value))
        {
            return value;
        }

        value = await client.GetFileAsync(fileId, cancellationToken);
        this.files[fileId] = value;
        return value;
    }
}
