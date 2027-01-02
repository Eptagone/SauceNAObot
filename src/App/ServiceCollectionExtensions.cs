// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NeoSmart.Caching.Sqlite;
using SauceNAO.App.Features.Anticheats;
using SauceNAO.App.Features.Sauce;
using SauceNAO.App.Resources;
using SauceNAO.App.Services;
using SauceNAO.App.Services.Media;
using SauceNAO.App.Workers;
using SauceNAO.Core.Configuration;
using SauceNAO.Core.Exceptions;
using SauceNAO.Core.Services;
using SauceNAO.Infrastructure;
using SauceNAO.Infrastructure.Http;
using Telegram.BotAPI;

namespace SauceNAO.App;

static class ServiceCollectionExtensions
{
    public static IServiceCollection AddEssentialServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        // Add caching services.
        var redisConnectionString = configuration.GetConnectionString("Cache");
        if (string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddSqliteCache(Path.Combine(Path.GetTempPath(), "snao-cache.db"));
        }
        else
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnectionString;
                options.InstanceName = "snao/";
            });
        }

        // Add localization services.
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.TryAddScoped<CultureContext>();
        services.TryAddSingleton<IBetterStringLocalizerFactory, BetterStringLocalizerFactory>();
        services.TryAddTransient(typeof(IBetterStringLocalizer<>), typeof(BetterStringLocalizer<>));

        // Add the infrastructure layer
        services.AddInfrastructureServices(configuration);

        // Add controllers
        services.AddControllers();

        return services;
    }

    public static IServiceCollection AddSauceNaoServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        // Bind and validate options from the configuration at startup
        services.AddSingleton<IValidateOptions<AppConfiguration>, AppConfigurationValidator>();
        services.AddSingleton<IValidateOptions<BotConfiguration>, BotConfigurationValidator>();
        services
            .AddOptions<AppConfiguration>()
            .Bind(configuration.GetSection(AppConfiguration.SectionName))
            .ValidateOnStart();
        services
            .AddOptions<BotConfiguration>()
            .Bind(configuration.GetSection(BotConfiguration.SectionName))
            .ValidateOnStart();
        services
            .AddOptions<FilesConfiguration>()
            .Bind(configuration.GetSection(FilesConfiguration.SectionName))
            .ValidateOnStart();

        // Configure the Telegram bot client
        services
            .AddHttpClient(
                nameof(TelegramBotClient),
                (provider, client) =>
                {
                    var options = provider.GetRequiredService<IOptions<BotConfiguration>>().Value;
                    client.BaseAddress = new Uri(
                        string.IsNullOrEmpty(options.ServerAddress)
                            ? TelegramBotClientOptions.BaseServerAddress
                            : options.ServerAddress
                    );
                }
            )
            .RemoveAllLoggers();
        services.AddScoped<ITelegramBotClient>(provider =>
        {
            var httpClientFactory = provider.GetRequiredService<IHttpClientFactory>();
            var botConfig = provider.GetRequiredService<IOptions<BotConfiguration>>().Value;
            var options = new TelegramBotClientOptions(
                botConfig.BotToken,
                httpClientFactory.CreateClient(nameof(TelegramBotClient))
            );
            if (!string.IsNullOrWhiteSpace(botConfig.ServerAddress))
            {
                options.ServerAddress = botConfig.ServerAddress;
            }
            return new TelegramBotClient(options);
        });

        // Register core services
        services.AddSingleton<IBotInfoProvider, BotInfoProvider>();
        services.AddSingleton<IFrameExtractor, FrameExtractor>();
        services.AddScoped<IStateManager, StateManager>();
        services.AddScoped<IContextProvider, ContextProvider>();
        services.AddScoped<IMediaExtractor, MediaExtractor>();
        services
            .AddHttpClient(
                nameof(MediaUrlGenerator),
                client => client.Timeout = TimeSpan.FromSeconds(30)
            )
            .AddHttpMessageHandler<TransientHttpRetryHandler>();
        services.AddScoped<IMediaUrlGenerator, MediaUrlGenerator>();
        services.AddScoped<IAnticheatService, AnticheatService>();
        services.AddScoped<ISauceHandler, SauceHandler>();

        // Register all required handlers from current assembly
        services.AddInternalHandlers<IInlineQueryHandler>();
        services.AddInternalHandlers<IMessageExceptionHandler>();
        services.AddInternalHandlers<IUserStateHandler>();
        services.AddCommandHandlers();
        services.AddInternalHandlers<IMessageHandler>();
        services.AddScoped<IUpdateHandler, UpdateHandler>();

        // Register the update handler pool
        services.AddSingleton<IUpdateHandlerPool, UpdateHandlerPool>();
        services.AddHostedService(provider =>
            (UpdateHandlerPool)provider.GetRequiredService<IUpdateHandlerPool>()
        );

        // Registers workers
        services.AddHostedService<SetupWorker>();
        services.AddHostedService<LongPollingWorker>();
        services.AddHostedService<HistoryCleanupWorker>();

        return services;
    }

    private static IServiceCollection AddCommandHandlers(this IServiceCollection services)
    {
        var commandTypes = Assembly
            .GetExecutingAssembly()
            .GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.IsAssignableTo(typeof(ICommandHandler)))
            .ToArray();

        foreach (var type in commandTypes)
        {
            services.AddScoped(type);
        }

        services.AddSingleton(new CommandRegistry(commandTypes));
        return services;
    }

    private static IServiceCollection AddInternalHandlers<T>(this IServiceCollection services)
    {
        // Register all command handlers from current assembly
        var commandHandlerTypes = Assembly
            .GetExecutingAssembly()
            .GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.IsAssignableTo(typeof(T)))
            .OrderBy(t =>
            {
                var attr = t.GetCustomAttribute<PriorityAttribute>();
                return attr is null ? 0 : attr.Priority;
            });
        foreach (var type in commandHandlerTypes)
        {
            services.AddScoped(typeof(T), type);
        }

        return services;
    }
}
