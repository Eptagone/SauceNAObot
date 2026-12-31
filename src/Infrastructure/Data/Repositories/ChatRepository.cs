// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Infrastructure.Data.Repositories;

sealed class ChatRepository(SnaoDbContext context)
    : RepositoryBase<ChatEntity>(context),
        IChatRepository
{
    /// <inheritdoc/>
    public async Task<ChatEntity> UpsertFromMessageAsync(
        Message message,
        CancellationToken cancellationToken
    )
    {
        var chatId = message.MigrateFromChatId ?? message.Chat.Id;
        var groupEntity = await context
            .Groups.AsNoTrackingWithIdentityResolution()
            .SingleOrDefaultAsync(g => g.ChatId == chatId, cancellationToken);

        if (groupEntity is null)
        {
            groupEntity = new ChatEntity(message.Chat.Id, message.Chat.Title!)
            {
                Username = message.Chat.Username,
            };
            return await this.InsertAsync(groupEntity, cancellationToken);
        }

        var changed = false;
        if (message.MigrateToChatId is not null && groupEntity.ChatId != message.MigrateToChatId)
        {
            groupEntity.ChatId = (long)message.MigrateToChatId;
            changed = true;
        }
        if (groupEntity.Title != message.Chat.Title!)
        {
            groupEntity.Title = message.Chat.Title!;
            changed = true;
        }
        if (groupEntity.Username != message.Chat.Username)
        {
            groupEntity.Username = message.Chat.Username;
            changed = true;
        }

        return changed ? await this.UpdateAsync(groupEntity, cancellationToken) : groupEntity;
    }
}
