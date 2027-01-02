// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Net;
using System.Net.Sockets;
using SauceNAO.Core.Exceptions.Media;
using SauceNAO.Core.Services;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Extensions.Commands;

namespace SauceNAO.App.Features.Sauce;

[
    BotCommand("sauce", "Look for the image sauce", ["source", "snao", "search", "salsa"]),
    LocalizedBotCommand("es", "salsa", "Buscar la salsa de la imagen"),
]
class SauceCommand(IMediaExtractor mediaExtractor, ISauceHandler handler) : ICommandHandler
{
    private const int MaxUrlLength = 2048;

    public async Task InvokeAsync(
        Message message,
        string[] args,
        CancellationToken cancellationToken
    )
    {
        var similarity = 55;
        string? imageUrl = null;

        if (args.Length > 0)
        {
            if (int.TryParse(args[0], out var sim))
            {
                similarity = Math.Clamp(sim, 10, 90);
                if (args.Length > 1 && TryValidatePublicImageUrl(args[1], out var validUrl))
                {
                    imageUrl = validUrl;
                }
            }
            else if (TryValidatePublicImageUrl(args[0], out var validUrl))
            {
                imageUrl = validUrl;
            }
        }

        if (imageUrl is not null)
        {
            await handler.HandleUrlAsync(message, imageUrl, similarity, cancellationToken);
            return;
        }

        var target = await mediaExtractor.DeepExtractAsync(message, cancellationToken);
        if (target is not null)
        {
            await handler.HandleAsync(target, similarity, cancellationToken);
            return;
        }

        if (TryValidatePublicImageUrl(message.ReplyToMessage?.Text, out var replyUrl))
        {
            await handler.HandleUrlAsync(message, replyUrl, similarity, cancellationToken);
            return;
        }

        throw new InvalidPhotoException(message) { MediaMessage = message };
    }

    internal static bool TryValidatePublicImageUrl(string? raw, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > MaxUrlLength || trimmed.Any(char.IsWhiteSpace))
        {
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        var host = uri.IdnHost.Trim('[', ']');
        if (string.IsNullOrEmpty(host))
        {
            return false;
        }

        if (IPAddress.TryParse(host, out var ip))
        {
            if (!IsPublicIpAddress(ip))
            {
                return false;
            }
        }
        else if (!IsPublicHostName(host))
        {
            return false;
        }

        normalizedUrl = uri.AbsoluteUri;
        return true;
    }

    private static bool IsPublicHostName(string host)
    {
        var lower = host.TrimEnd('.').ToLowerInvariant();
        if (!lower.Contains('.'))
        {
            return false;
        }

        return !lower.EndsWith(".localhost", StringComparison.Ordinal)
            && !lower.EndsWith(".local", StringComparison.Ordinal)
            && !lower.EndsWith(".internal", StringComparison.Ordinal)
            && !lower.EndsWith(".home.arpa", StringComparison.Ordinal);
    }

    private static bool IsPublicIpAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ip))
        {
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = ip.GetAddressBytes();
            return bytes[0] switch
            {
                0 => false, // 0.0.0.0/8
                10 => false, // 10.0.0.0/8
                100 when bytes[1] is >= 64 and <= 127 => false, // 100.64.0.0/10 CGNAT
                127 => false, // 127.0.0.0/8
                169 when bytes[1] == 254 => false, // 169.254.0.0/16 link-local
                172 when bytes[1] is >= 16 and <= 31 => false, // 172.16.0.0/12
                192 when bytes[1] == 168 => false, // 192.168.0.0/16
                >= 224 => false, // multicast & reserved
                _ => true,
            };
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (
                ip.Equals(IPAddress.IPv6None)
                || ip.Equals(IPAddress.IPv6Any)
                || ip.IsIPv6LinkLocal
                || ip.IsIPv6SiteLocal
                || ip.IsIPv6Multicast
            )
            {
                return false;
            }

            var bytes = ip.GetAddressBytes();
            // fc00::/7 unique local addresses
            if ((bytes[0] & 0xFE) == 0xFC)
            {
                return false;
            }

            return true;
        }

        return false;
    }
}
