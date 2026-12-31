// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SauceNAO.App.Controllers;
using SauceNAO.Core.Configuration;
using SauceNAO.Tests.TestDoubles;
using Telegram.BotAPI.GettingUpdates;

namespace SauceNAO.Tests;

public class ControllersSecurityTests
{
    private sealed class DummyHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    [Test]
    [Arguments("../secret.txt")]
    [Arguments("sub/file.txt")]
    [Arguments("")]
    public async Task TemporalFileController_GetTemporalFile_RejectsPathTraversal(string fileName)
    {
        var controller = new TemporalFileController(
            new FakeTelegramBotClient(),
            new DummyHttpClientFactory(),
            Options.Create(new BotConfiguration { BotToken = "test-token" })
        );

        var result = controller.GetTemporalFile(fileName);

        await Assert.That(result).IsTypeOf<BadRequestObjectResult>();
    }

    [Test]
    public async Task TemporalFileController_GetTemporalFile_ServesValidFile()
    {
        var tempFolder = Path.Join(
            Path.GetTempPath(),
            typeof(TemporalFileController).Assembly.GetName().Name
        );
        Directory.CreateDirectory(tempFolder);
        var fileName = $"tunit-{Guid.NewGuid():N}.txt";
        var fullPath = Path.Join(tempFolder, fileName);
        await File.WriteAllTextAsync(fullPath, "hello");

        try
        {
            var controller = new TemporalFileController(
                new FakeTelegramBotClient(),
                new DummyHttpClientFactory(),
                Options.Create(new BotConfiguration { BotToken = "test-token" })
            );

            var result = controller.GetTemporalFile(fileName);

            await Assert.That(result).IsTypeOf<PhysicalFileResult>();
        }
        finally
        {
            File.Delete(fullPath);
        }
    }

    [Test]
    [Arguments("../etc/passwd")]
    [Arguments("/etc/passwd")]
    [Arguments("")]
    public async Task TemporalFileController_GetFile_RejectsPathTraversal(string fileName)
    {
        var controller = new TemporalFileController(
            new FakeTelegramBotClient(),
            new DummyHttpClientFactory(),
            Options.Create(
                new BotConfiguration
                {
                    BotToken = "test-token",
                    ServerAddress = "http://localhost:8081",
                }
            )
        );

        var result = await controller.GetFile(fileName);

        await Assert.That(result).IsTypeOf<BadRequestObjectResult>();
    }

    [Test]
    [Arguments(null, "anything")]
    [Arguments("", "")]
    [Arguments("expected-secret", "wrong-secret")]
    public async Task WebhookController_RejectsMissingOrInvalidSecretToken(
        string? configuredSecret,
        string providedSecret
    )
    {
        var pool = new FakeUpdateHandlerPool();
        var controller = new WebhookController(
            pool,
            Options.Create(
                new BotConfiguration { BotToken = "test-token", SecretToken = configuredSecret }
            )
        );

        var result = controller.Index(providedSecret, new Update { UpdateId = 1 });

        await Assert.That(result).IsTypeOf<UnauthorizedResult>();
        await Assert.That(pool.Updates.Count).IsEqualTo(0);
    }

    [Test]
    public async Task WebhookController_AcceptsMatchingSecretToken()
    {
        var pool = new FakeUpdateHandlerPool();
        var controller = new WebhookController(
            pool,
            Options.Create(
                new BotConfiguration { BotToken = "test-token", SecretToken = "my-secret-token" }
            )
        );

        var result = controller.Index("my-secret-token", new Update { UpdateId = 42 });

        await Assert.That(result).IsTypeOf<AcceptedResult>();
        await Assert.That(pool.Updates.Count).IsEqualTo(1);
    }
}
