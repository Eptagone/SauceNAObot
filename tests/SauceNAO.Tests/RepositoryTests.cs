// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SauceNAO.Core.Entities.UserAggregate;
using SauceNAO.Infrastructure.Data;
using SauceNAO.Infrastructure.Data.Repositories;
using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Tests;

public class RepositoryTests
{
    private sealed class TestSnaoDbContext(DbContextOptions options) : SnaoDbContext(options)
    {
        public int SaveChangesCalls { get; private set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.GetDefaultValueSql() == "now()")
                    {
                        property.SetDefaultValueSql("CURRENT_TIMESTAMP");
                    }
                }
            }
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.SaveChangesCalls++;
            return base.SaveChangesAsync(cancellationToken);
        }
    }

    private static async Task<(
        SqliteConnection Connection,
        TestSnaoDbContext Context
    )> CreateDbAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SnaoDbContext>()
            .UseSqlite(connection)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;
        var context = new TestSnaoDbContext(options);
        await context.Database.EnsureCreatedAsync();
        return (connection, context);
    }

    [Test]
    public async Task UserRepository_UpsertAsync_SkipsUpdateWhenUnchangedAndRespectsFixedLanguage()
    {
        var (connection, context) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = context;

        var repo = new UserRepository(context);
        var tgUser = new User
        {
            Id = 1001,
            FirstName = "Alice",
            LastName = "Smith",
            Username = "alice",
            LanguageCode = "en",
        };

        var inserted = await repo.UpsertAsync(tgUser, isDm: true, default);
        await Assert.That(context.SaveChangesCalls).IsEqualTo(1);
        await Assert.That(inserted.HasStartedDm).IsTrue();

        // Identical user -> no DB write
        await repo.UpsertAsync(tgUser, isDm: true, default);
        await Assert.That(context.SaveChangesCalls).IsEqualTo(1);

        // Changed name -> triggers DB update
        tgUser.FirstName = "Alicia";
        var updated = await repo.UpsertAsync(tgUser, isDm: true, default);
        await Assert.That(context.SaveChangesCalls).IsEqualTo(2);
        await Assert.That(updated.FirstName).IsEqualTo("Alicia");

        // Fixed language should not be overwritten by Telegram user's LanguageCode
        updated.LanguageCode = "es";
        updated.UseFixedLanguage = true;
        await repo.UpdateAsync(updated, default);
        var callsBefore = context.SaveChangesCalls;

        tgUser.LanguageCode = "fr";
        var afterFixed = await repo.UpsertAsync(tgUser, isDm: true, default);
        await Assert.That(afterFixed.LanguageCode).IsEqualTo("es");
        await Assert.That(context.SaveChangesCalls).IsEqualTo(callsBefore);
    }

    [Test]
    public async Task ChatRepository_UpsertFromMessageAsync_SkipsUnchangedAndHandlesMigration()
    {
        var (connection, context) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = context;

        var repo = new ChatRepository(context);
        var msg = new Message
        {
            Chat = new Chat
            {
                Id = -100,
                Title = "Art Chat",
                Username = "artchat",
            },
        };

        await repo.UpsertFromMessageAsync(msg, default);
        await Assert.That(context.SaveChangesCalls).IsEqualTo(1);

        // Unchanged chat -> no DB write
        await repo.UpsertFromMessageAsync(msg, default);
        await Assert.That(context.SaveChangesCalls).IsEqualTo(1);

        // Chat migration -> updates ChatId
        var migrateMsg = new Message
        {
            Chat = new Chat
            {
                Id = -100,
                Title = "Art Chat",
                Username = "artchat",
            },
            MigrateToChatId = -100123456,
        };
        var migrated = await repo.UpsertFromMessageAsync(migrateMsg, default);
        await Assert.That(context.SaveChangesCalls).IsEqualTo(2);
        await Assert.That(migrated.ChatId).IsEqualTo(-100123456);
    }

    [Test]
    public async Task ApiKeyRepository_InsertAsync_PersistsAndDetachesEntities()
    {
        var (connection, context) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = context;

        var userRepo = new UserRepository(context);
        var user = await userRepo.UpsertAsync(
            new User { Id = 2002, FirstName = "Bob" },
            isDm: true,
            default
        );

        var apiKeyRepo = new ApiKeyRepository(context);
        var key = new ApiKey("primary", "secret-key-value") { Owner = user, IsPublic = false };
        await apiKeyRepo.InsertAsync(key, CancellationToken.None);

        await Assert.That(context.ChangeTracker.Entries().Any()).IsFalse();
        var loaded = (await apiKeyRepo.GetByUserIdAsync(2002, default)).ToList();
        await Assert.That(loaded.Count).IsEqualTo(1);
        await Assert.That(loaded[0].Name).IsEqualTo("primary");
    }
}
