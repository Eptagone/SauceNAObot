// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableMethods;

namespace SauceNAO.App.Services;

sealed class BotInfoProvider(IServiceScopeFactory scopeFactory) : IBotInfoProvider, IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile string? username;

    public async Task<string?> GetUsernameAsync(CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(this.username))
        {
            return this.username;
        }

        await this.gate.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(this.username))
            {
                return this.username;
            }

            using var scope = scopeFactory.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<ITelegramBotClient>();
            var me = await client.GetMeAsync(cancellationToken);
            this.username = me.Username;
            return this.username;
        }
        finally
        {
            this.gate.Release();
        }
    }

    public void Dispose() => this.gate.Dispose();
}
