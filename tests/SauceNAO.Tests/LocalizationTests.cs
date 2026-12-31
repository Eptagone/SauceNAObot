// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SauceNAO.App.Exceptions;
using SauceNAO.App.Features.ApiKeys;
using SauceNAO.App.Features.Sauce;
using SauceNAO.App.Resources;

namespace SauceNAO.Tests;

public class LocalizationTests
{
    private static BetterStringLocalizerFactory CreateFactory() =>
        new(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance
        );

    [Test]
    public async Task ConcurrentScopes_AreIsolated_WhenSharingSingletonFactory()
    {
        var factory = CreateFactory();
        var languages = new[]
        {
            ("en", "An error occurred while processing your command."),
            ("es", "Ocurrio\u0301 un error al procesar tu comando"),
            ("id", "Terjadi kesalahan saat memproses perintah Anda."),
            ("pt-br", "Ocorreu um erro ao processar seu comando"),
            ("ru", "При обработке вашей команды произошла ошибка."),
            ("zh-Hans", "处理您的命令时发生错误。"),
        };

        var tasks = Enumerable
            .Range(0, 60)
            .Select(async i =>
            {
                var (lang, expected) = languages[i % languages.Length];
                var cultureContext = new CultureContext();
                var localizer = new BetterStringLocalizer<CommandExceptionHandler>(
                    factory,
                    cultureContext
                );

                if (lang != "en")
                {
                    cultureContext.SetCulture(lang);
                }

                await Task.Yield();
                var actual = localizer["Message"].Value;
                await Assert.That(actual).IsEqualTo(expected);
            });

        await Task.WhenAll(tasks);
    }

    [Test]
    public async Task CultureContext_IgnoresInvalidLanguageCode()
    {
        var cultureContext = new CultureContext();
        cultureContext.SetCulture("es");
        cultureContext.SetCulture("not_a_real_culture_12345!!!");

        await Assert.That(cultureContext.Culture?.Name).IsEqualTo("es");
    }

    [Test]
    public async Task FixedTranslations_ResolveProperlyAcrossLanguages()
    {
        var factory = CreateFactory();

        // Russian ApiKeyExceptionHandler.InvalidKey is translated (no longer English)
        var ruCtx = new CultureContext();
        ruCtx.SetCulture("ru");
        var apiKeyLocalizer = new BetterStringLocalizer<ApiKeyExceptionHandler>(factory, ruCtx);
        var ruInvalidKey = apiKeyLocalizer["InvalidKey"];
        await Assert.That(ruInvalidKey.ResourceNotFound).IsFalse();
        await Assert.That(ruInvalidKey.Value).DoesNotContain("The given API key is invalid");

        // Indonesian SauceHistoryExplorer.HistoryEmpty is translated
        var idCtx = new CultureContext();
        idCtx.SetCulture("id");
        var historyLocalizer = new BetterStringLocalizer<SauceHistoryExplorer>(factory, idCtx);
        var idHistoryEmpty = historyLocalizer["HistoryEmpty"];
        await Assert.That(idHistoryEmpty.ResourceNotFound).IsFalse();
        await Assert.That(idHistoryEmpty.Value).DoesNotContain("You haven't searched anything yet");

        // MediaExceptionHandler.UnknownError exists across all languages
        foreach (var lang in new[] { "", "es", "id", "pt-br", "ru", "zh-Hans" })
        {
            var ctx = new CultureContext();
            ctx.SetCulture(lang);
            var mediaLocalizer = new BetterStringLocalizer<MediaExceptionHandler>(factory, ctx);
            var unknown = mediaLocalizer["UnknownError"];
            await Assert.That(unknown.ResourceNotFound).IsFalse();
            await Assert.That(unknown.Value).IsNotEqualTo("UnknownError");
        }

        // DeleteApiKeyHandler.DeletionCancelled exists
        var deleteLocalizer = new BetterStringLocalizer<DeleteApiKeyHandler>(
            factory,
            new CultureContext()
        );
        await Assert.That(deleteLocalizer["DeletionCancelled"].ResourceNotFound).IsFalse();
    }
}
