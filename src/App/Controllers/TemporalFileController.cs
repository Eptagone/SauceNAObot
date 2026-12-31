// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using SauceNAO.Core.Configuration;
using Telegram.BotAPI;
using Telegram.BotAPI.Extensions;

namespace SauceNAO.App.Controllers;

[ApiController]
public sealed class TemporalFileController(
    ITelegramBotClient client,
    IHttpClientFactory httpClientFactory,
    IOptions<BotConfiguration> options
) : ControllerBase
{
    [HttpGet("temp/{fileName}")]
    [ResponseCache(Duration = 3600)]
    public IActionResult GetTemporalFile(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName)
        {
            return this.BadRequest("Invalid file name.");
        }

        var tempFolderPath = Path.GetFullPath(
            Path.Join(Path.GetTempPath(), Assembly.GetExecutingAssembly().GetName().Name)
        );
        if (!Directory.Exists(tempFolderPath))
        {
            return this.NotFound("No temporal files found.");
        }

        var filePath = Path.GetFullPath(Path.Join(tempFolderPath, fileName));
        if (
            !filePath.StartsWith(
                tempFolderPath + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return this.BadRequest("Invalid file name.");
        }

        if (!Path.Exists(filePath))
        {
            return this.NotFound("No temporal file found.");
        }

        // Try to get the content type of the file.
        new FileExtensionContentTypeProvider().TryGetContentType(filePath, out var contentType);
        return this.PhysicalFile(filePath, contentType ?? "application/octet-stream");
    }

    [HttpGet("file/{*fileName}")]
    [ResponseCache(Duration = 60)]
    public async Task<IActionResult> GetFile(string fileName)
    {
        if (string.IsNullOrEmpty(options.Value.ServerAddress))
        {
            return this.NotFound("File not found.");
        }

        if (
            string.IsNullOrWhiteSpace(fileName)
            || Path.IsPathRooted(fileName)
            || fileName.Replace('\\', '/').Split('/').Any(segment => segment == "..")
        )
        {
            return this.BadRequest("Invalid file path.");
        }

        var downloadUrl = client.BuildFileDownloadLink(fileName);
        using var httpClient = httpClientFactory.CreateClient();

        try
        {
            var stream = await httpClient.GetStreamAsync(downloadUrl);
            // Try to get the content type of the file.
            new FileExtensionContentTypeProvider().TryGetContentType(fileName, out var contentType);
            return this.File(stream, contentType ?? "application/octet-stream");
        }
        catch (HttpRequestException exp)
        {
            if (exp.StatusCode == HttpStatusCode.NotFound)
            {
                return this.NotFound("File not found.");
            }

            throw;
        }
    }
}
