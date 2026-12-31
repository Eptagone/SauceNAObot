// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities.UserAggregate;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Infrastructure.Data.Repositories;

sealed class UserRepository(SnaoDbContext context)
    : RepositoryBase<UserEntity>(context),
        IUserRepository
{
    public async Task<UserEntity> UpsertAsync(
        User user,
        bool isDm,
        CancellationToken cancellationToken
    )
    {
        var userEntity = await context
            .Users.AsNoTrackingWithIdentityResolution()
            .SingleOrDefaultAsync(u => u.UserId == user.Id, cancellationToken);
        if (userEntity is null)
        {
            userEntity = new UserEntity(user.Id, user.FirstName)
            {
                Username = user.Username,
                LastName = user.LastName,
                LanguageCode = user.LanguageCode,
                HasStartedDm = isDm,
            };
            return await this.InsertAsync(userEntity, cancellationToken);
        }

        var changed = false;
        if (userEntity.Username != user.Username)
        {
            userEntity.Username = user.Username;
            changed = true;
        }
        if (userEntity.FirstName != user.FirstName)
        {
            userEntity.FirstName = user.FirstName;
            changed = true;
        }
        if (userEntity.LastName != user.LastName)
        {
            userEntity.LastName = user.LastName;
            changed = true;
        }
        if (!userEntity.UseFixedLanguage && userEntity.LanguageCode != user.LanguageCode)
        {
            userEntity.LanguageCode = user.LanguageCode;
            changed = true;
        }
        if (!userEntity.HasStartedDm && isDm)
        {
            userEntity.HasStartedDm = true;
            changed = true;
        }

        return changed ? await this.UpdateAsync(userEntity, cancellationToken) : userEntity;
    }

    public async Task<IReadOnlyDictionary<string, int>> GetLanguageCodesAsync(
        CancellationToken cancellationToken
    )
    {
        var languages = context
            .Users.AsNoTracking()
            .GroupBy(u => u.LanguageCode)
            .Select(u => new { LanguageCode = u.Key, Count = u.Count() });

        return await languages.ToDictionaryAsync(
            lc => lc.LanguageCode ?? "default",
            lc => lc.Count,
            cancellationToken
        );
    }
}
