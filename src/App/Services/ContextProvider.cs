// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.App.Resources;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Entities.UserAggregate;
using SauceNAO.Core.Services;
using Telegram.BotAPI;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.App.Services;

sealed class ContextProvider(
    IUserRepository users,
    IChatRepository groups,
    CultureContext cultureContext
) : IContextProvider
{
    private readonly Dictionary<long, UserEntity> cachedUsers = [];
    private readonly Dictionary<long, ChatEntity> cachedGroups = [];

    public async Task<UserEntity> LoadAsync(Message message, CancellationToken cancellationToken)
    {
        var (user, _) = await this.LoadAllAsync(message, cancellationToken);
        return user;
    }

    public async Task<UserEntity> LoadAsync(User from, CancellationToken cancellationToken)
    {
        if (!this.cachedUsers.TryGetValue(from.Id, out var user))
        {
            user = await users.UpsertAsync(from, false, cancellationToken);
            this.cachedUsers[from.Id] = user;
        }

        if (user.LanguageCode is not null)
        {
            cultureContext.SetCulture(user.LanguageCode);
        }
        return user;
    }

    public async Task<(UserEntity user, ChatEntity? group)> LoadAllAsync(
        Message message,
        CancellationToken cancellationToken
    )
    {
        var isPrivateChat = message.Chat.Type == ChatTypes.Private;
        var from = message.From!;

        if (!this.cachedUsers.TryGetValue(from.Id, out var user))
        {
            user = await users.UpsertAsync(from, isPrivateChat, cancellationToken);
            this.cachedUsers[from.Id] = user;
        }

        ChatEntity? group = null;
        if (!isPrivateChat)
        {
            if (!this.cachedGroups.TryGetValue(message.Chat.Id, out group))
            {
                group = await groups.UpsertFromMessageAsync(message, cancellationToken);
                this.cachedGroups[message.Chat.Id] = group;
            }
        }

        if (user.LanguageCode is not null)
        {
            cultureContext.SetCulture(user.LanguageCode);
        }
        else if (group?.LanguageCode is not null)
        {
            cultureContext.SetCulture(group.LanguageCode);
        }
        return (user, group);
    }
}
