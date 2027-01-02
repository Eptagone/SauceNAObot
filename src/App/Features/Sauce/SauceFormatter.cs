// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Text;
using SauceNAO.App.Resources;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Extensions;
using SauceModel = SauceNAO.Core.Models.Sauce;

namespace SauceNAO.App.Features.Sauce;

internal static class SauceFormatter
{
    private static readonly IReadOnlyDictionary<string, string> Sites = new Dictionary<
        string,
        string
    >
    {
        { "pixiv", "Pixiv" },
        { "danbooru", "Danbooru" },
        { "gelbooru", "Gelbooru" },
        { "sankaku", "Sankaku" },
        { "anime-pictures.net", "Anime Pictures" },
        { "yande.re", "Yandere" },
        { "imdb", "IMDB" },
        { "deviantart", "Deviantart" },
        { "patreon", "Patreon" },
        { "anilist", "AniList" },
        { "artstation", "ArtStation" },
        { "twitter", "Twitter" },
        { "x.com", "X" },
        { "nijie.info", "Nijie" },
        { "pawoo.net", "Pawoo" },
        { "seiga.nicovideo.jp", "Seiga Nicovideo" },
        { "tumblr.com", "Tumblr" },
        { "anidb.net", "Anidb" },
        { "sankakucomplex.com", "Sankaku" },
        { "mangadex.org", "MangaDex" },
        { "mangaupdates.com", "MangaUpdates" },
        { "myanimelist.net", "MyAnimeList" },
        { "furaffinity.net", "FurAffinity" },
        { "fakku.net", "FAKKU!" },
        { "nhentai.net", "nhentai" },
        { "e-hentai.org", "E-Hentai" },
        { "e621.net", "e621" },
        { "kemono.su", "Kemono" },
    };

    public static ValueTuple<string, InlineKeyboardMarkup> Format(
        IEnumerable<SauceModel> sauces,
        IBetterStringLocalizer<SauceHandler> localizer,
        int maxLength = 4096
    )
    {
        var builder = new StringBuilder();
        var title = sauces.Select(s => s.Title).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var author = sauces.Select(s => s.Author).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var characters = sauces
            .Select(s => s.Characters)
            .FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var material = sauces.Select(s => s.Material).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var part = sauces.Select(r => r.Part).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var year = sauces.Select(r => r.Year).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var estimationTime = sauces
            .Select(r => r.EstimationTime)
            .FirstOrDefault(v => !string.IsNullOrEmpty(v));

        var maxMessageLength = Math.Max(1, maxLength);

        if (!string.IsNullOrEmpty(title))
        {
            AppendFormattedLine(builder, HtmlTextFormatter.Bold(title), maxMessageLength);
            if (builder.Length + Environment.NewLine.Length <= maxMessageLength)
            {
                builder.AppendLine();
            }
        }
        if (!string.IsNullOrEmpty(characters))
        {
            var label = characters.Contains(',') ? localizer["Characters"] : localizer["Character"];
            AppendField(builder, label, characters, maxMessageLength);
        }
        if (!string.IsNullOrEmpty(material))
        {
            AppendField(builder, localizer["Material"], material, maxMessageLength);
        }
        if (!string.IsNullOrEmpty(part))
        {
            AppendField(builder, localizer["Part"], part, maxMessageLength);
        }
        if (!string.IsNullOrEmpty(author))
        {
            AppendField(builder, localizer["Creator"], author, maxMessageLength);
        }
        if (!string.IsNullOrEmpty(year))
        {
            AppendField(builder, localizer["Year"], year, maxMessageLength);
        }
        if (!string.IsNullOrEmpty(estimationTime))
        {
            AppendField(builder, localizer["EstimationTime"], estimationTime, maxMessageLength);
        }

        var keyboard = BuildKeyboard(sauces);
        var sauceMsg = builder.ToString();
        if (string.IsNullOrWhiteSpace(sauceMsg))
        {
            sauceMsg = "Unknown sauce";
        }

        return (sauceMsg, keyboard);
    }

    private static InlineKeyboardMarkup BuildKeyboard(IEnumerable<SauceModel> sauces)
    {
        var keyboard = new InlineKeyboardBuilder();
        foreach (var originalUrl in sauces.SelectMany(r => r.Links).Distinct())
        {
            if (
                !Uri.IsWellFormedUriString(originalUrl, UriKind.Absolute)
                || originalUrl.Split("://").Length > 2
            )
            {
                continue;
            }

            var finalUrl = originalUrl;
            var text = "URL";
            if (originalUrl.Contains("i.pximg.net"))
            {
                string pid = Path.GetFileNameWithoutExtension(originalUrl);
                finalUrl = $"https://www.pixiv.net/artworks/{pid.Split('_')[0]}";
            }
            else if (originalUrl.Contains("kemono.party"))
            {
                finalUrl = originalUrl.Replace("kemono.party", "kemono.su");
            }

            foreach (var site in Sites)
            {
                if (finalUrl.Contains(site.Key))
                {
                    text = site.Value;
                    break;
                }
            }

            if (keyboard.Any() && keyboard.Last().Count() >= 3)
            {
                keyboard.AppendRow();
            }
            keyboard.AppendUrl(text, finalUrl);
        }

        return new InlineKeyboardMarkup(keyboard);
    }

    private static void AppendFormattedLine(StringBuilder builder, string line, int maxLength)
    {
        if (builder.Length + line.Length + Environment.NewLine.Length <= maxLength)
        {
            builder.AppendLine(line);
        }
    }

    private static void AppendField(
        StringBuilder builder,
        string label,
        string value,
        int maxLength
    )
    {
        var prefix = HtmlTextFormatter.Bold($"{label}: ");
        var available = maxLength - builder.Length - prefix.Length - Environment.NewLine.Length;
        if (available <= 0)
        {
            return;
        }

        var encoded = HtmlTextFormatter.EncodeHtmlCharacters(value);
        if (encoded.Length > available)
        {
            // Trim raw value iteratively so we never split an HTML entity.
            var trimmed = value;
            while (trimmed.Length > 0)
            {
                trimmed = trimmed[..Math.Min(trimmed.Length - 1, available)];
                encoded = HtmlTextFormatter.EncodeHtmlCharacters(trimmed) + "...";
                if (encoded.Length <= available)
                {
                    break;
                }
            }
            if (encoded.Length > available)
            {
                return;
            }
        }

        builder.Append(prefix);
        builder.AppendLine(encoded);
    }
}
