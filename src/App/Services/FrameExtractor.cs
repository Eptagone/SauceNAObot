// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Diagnostics;
using Microsoft.Extensions.Options;
using SauceNAO.Core.Configuration;
using SauceNAO.Core.Exceptions;
using SauceNAO.Core.Services;

namespace SauceNAO.App.Services;

/// <summary>
/// Provides functionality to extract frames from video files.
/// </summary>
/// <param name="options">The application options.</param>
sealed class FrameExtractor(IOptions<FilesConfiguration> options) : IFrameExtractor
{
    private readonly string ffmpegPath = options.Value.FFmpegPath ?? "ffmpeg";

    /// <inheritdoc/>
    public async Task ExtractAsync(
        string input,
        string output,
        CancellationToken cancellationToken
    )
    {
        using Process convtask = new();
        convtask.StartInfo.FileName = this.ffmpegPath;
        convtask.StartInfo.ArgumentList.Add("-i");
        convtask.StartInfo.ArgumentList.Add(input);
        convtask.StartInfo.ArgumentList.Add("-frames:v");
        convtask.StartInfo.ArgumentList.Add("1");
        convtask.StartInfo.ArgumentList.Add("-q:v");
        convtask.StartInfo.ArgumentList.Add("2");
        convtask.StartInfo.ArgumentList.Add("-update");
        convtask.StartInfo.ArgumentList.Add("1");
        convtask.StartInfo.ArgumentList.Add(output);
        convtask.StartInfo.ArgumentList.Add("-y");
        convtask.StartInfo.UseShellExecute = false;
        convtask.StartInfo.RedirectStandardOutput = false;
        convtask.StartInfo.RedirectStandardError = true;

        try
        {
            convtask.Start();
        }
        catch (Exception ex)
        {
            throw new FFmpegException($"Failed to start FFmpeg: {ex.Message}");
        }

        var errorTask = convtask.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await convtask.WaitForExitAsync(cancellationToken);
        }
        catch
        {
            try
            {
                if (!convtask.HasExited)
                {
                    convtask.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore cleanup failure if process already exited.
            }
            throw;
        }

        var log = await errorTask;
        if (convtask.ExitCode != 0)
        {
            throw new FFmpegException(log);
        }
    }
}
