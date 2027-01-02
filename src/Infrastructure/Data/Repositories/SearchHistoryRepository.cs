// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using System.Runtime.InteropServices;
using Microsoft.EntityFrameworkCore;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities.UserAggregate;

namespace SauceNAO.Infrastructure.Data.Repositories;

sealed class SearchHistoryRepository(SnaoDbContext context)
    : RepositoryBase<SearchRecord>(context),
        ISearchHistoryRepository
{
    public Task<SearchRecord?> FirstWithMediaAndSimilarityAsync(
        long userId,
        int mediaId,
        float similarity,
        CancellationToken cancellationToken = default
    )
    {
        return context
            .SearchRecords.AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.User.Id == userId && s.Media.Id == mediaId && s.Similarity == similarity,
                cancellationToken
            );
    }

    internal const int MaxSearchTokens = 6;

    public async Task<IEnumerable<SearchRecord>> SearchAsync(
        long userId,
        string? searchTerm = null,
        int limit = 10,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        await this.BuildSearchQuery(userId, searchTerm, limit, offset)
            .ToListAsync(cancellationToken);

    internal IQueryable<SearchRecord> BuildSearchQuery(
        long userId,
        string? searchTerm = null,
        int limit = 10,
        int offset = 0
    )
    {
        var safeLimit = Math.Max(1, limit);
        var safeOffset = Math.Max(0, offset);

        var query = context
            .SearchRecords.AsNoTracking()
            .Include(s => s.Media)
            .Where(s => s.User.UserId == userId)
            .Where(record => record.Media.Sauces.Any(s => s.Similarity >= record.Similarity));

        var tokens = ParseSearchTokens(searchTerm);
        foreach (var token in tokens)
        {
            var pattern = $"%{EscapeLikePattern(token)}%";
            query = query.Where(record =>
                record.Media.Sauces.Any(s =>
                    s.Similarity >= record.Similarity
                    && (
                        EF.Functions.ILike(
                            (s.Title ?? "")
                                + " "
                                + (s.Author ?? "")
                                + " "
                                + (s.Characters ?? "")
                                + " "
                                + (s.Material ?? "")
                                + " "
                                + (s.Part ?? "")
                                + " "
                                + (s.Year ?? ""),
                            pattern,
                            "\\"
                        ) || s.Links.Any(link => EF.Functions.ILike(link, pattern, "\\"))
                    )
                )
            );
        }

        return query.OrderByDescending(s => s.UpdatedAt).Skip(safeOffset).Take(safeLimit);
    }

    internal static string[] ParseSearchTokens(string? searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            return [];
        }

        return searchTerm
            .Split(
                (char[]?)null,
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            )
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxSearchTokens)
            .ToArray();
    }

    internal static string EscapeLikePattern(string token) =>
        token.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    public override async Task<SearchRecord> InsertAsync(
        SearchRecord entity,
        [Optional] CancellationToken cancellationToken
    )
    {
        context.Attach(entity.User);
        context.Attach(entity.Media);
        var value = await base.InsertAsync(entity, cancellationToken);
        context.Entry(entity).State = EntityState.Detached;
        context.Entry(entity.Media).State = EntityState.Detached;
        return value;
    }

    public Task ClearUserHistoryAsync(long userId, CancellationToken cancellationToken = default) =>
        context
            .SearchRecords.Where(s => s.User.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteOlderThanAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default
    ) =>
        context
            .SearchRecords.Where(s => s.UpdatedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
}
