// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SauceNAO.Core.Data;
using SauceNAO.Core.Services;
using SauceNAO.Infrastructure.Data;
using SauceNAO.Infrastructure.Data.Repositories;
using SauceNAO.Infrastructure.Http;
using SauceNAO.Infrastructure.Services;

namespace SauceNAO.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        // Configure the database
        services.AddDbContext<SnaoDbContext>(options =>
            options
                .UseNpgsql(configuration.GetConnectionString("Default"))
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
                .UseSnakeCaseNamingConvention()
        );
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

        // Configure HTTP resilience and SauceNAO client
        services.AddTransient<TransientHttpRetryHandler>();
        services
            .AddHttpClient<ISauceNAOClient, SauceNAOClient>(client =>
            {
                client.BaseAddress = new Uri(SauceNAOClient.SAUCENAO_ENDPOINT);
                client.Timeout = TimeSpan.FromSeconds(20);
            })
            .AddHttpMessageHandler<TransientHttpRetryHandler>();

        // Add repositories
        services.AddScoped<AnticheatBotRepository>();
        services.AddScoped<IAnticheatBotRepository>(sp => new CachedAnticheatBotRepository(
            sp.GetRequiredService<AnticheatBotRepository>(),
            sp.GetRequiredService<IDistributedCache>(),
            sp.GetRequiredService<ILogger<CachedAnticheatBotRepository>>()
        ));
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
        services.AddScoped<IChatRepository, ChatRepository>();
        services.AddScoped<IMediaFileRepository, MediaFileRepository>();
        services.AddScoped<ISearchHistoryRepository, SearchHistoryRepository>();
        services.AddScoped<IUserRepository, UserRepository>();

        return services;
    }
}
