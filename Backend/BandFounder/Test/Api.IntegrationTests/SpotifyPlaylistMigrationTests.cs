using BandFounder.Api.Migrations;
using BandFounder.Domain.Entities;
using BandFounder.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Api.IntegrationTests;

[TestFixture]
public class SpotifyPlaylistMigrationTests
{
    [Test]
    public async Task Upgrade_RemovesOrphanSourcesAndPreservesValidMembership()
    {
        var connection = new NpgsqlConnectionStringBuilder(PostgresFixture.ConnectionString)
        {
            Database = $"playlist_migration_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<BandFounderDbContext>()
            .UseNpgsql(connection.ConnectionString, npgsql => npgsql.MigrationsAssembly("BandFounder.Api"))
            .Options;
        await using var db = new BandFounderDbContext(options);
        try
        {
            await db.GetService<IMigrator>().MigrateAsync(nameof(AddArtistSourcesAndLinkedPlaylists));

            var original = CreateAccount("original");
            var other = CreateAccount("other");
            var validPlaylistId = "valid-for-original";
            var crossAccountPlaylistId = "valid-for-other";
            original.LinkedPlaylists.Add(CreatePlaylist(original.Id, validPlaylistId));
            other.LinkedPlaylists.Add(CreatePlaylist(other.Id, crossAccountPlaylistId));
            var manual = new Artist { Id = "manual", Name = "Manual" };
            original.HoldArtist(manual, ArtistSource.Manual());
            original.HoldArtist(manual, ArtistSource.FromLinkedPlaylist(crossAccountPlaylistId));
            original.HoldArtist(new Artist { Id = "valid", Name = "Valid playlist source" },
                ArtistSource.FromLinkedPlaylist(validPlaylistId));
            original.HoldArtist(new Artist { Id = "orphan", Name = "Orphan source" },
                ArtistSource.FromLinkedPlaylist(crossAccountPlaylistId));
            db.Accounts.AddRange(original, other);
            await db.SaveChangesAsync();

            var expiry = DateTime.UtcNow.AddHours(1);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "SpotifyTokens" ("AccountId", "AccessToken", "RefreshToken", "ExpirationDate")
                 VALUES ({original.Id}, 'access-token', 'refresh-token', {expiry})
                 """);

            await db.Database.MigrateAsync();
            db.ChangeTracker.Clear();

            var memberships = await db.AccountArtists.Include(link => link.Sources)
                .ToDictionaryAsync(link => link.ArtistId);
            Assert.That(memberships.Keys, Is.EquivalentTo(new[] { "manual", "valid" }));
            Assert.That(memberships["manual"].Sources.Single().ToSource(), Is.EqualTo(ArtistSource.Manual()));
            Assert.That(memberships["valid"].Sources.Single().ToSource(),
                Is.EqualTo(ArtistSource.FromLinkedPlaylist(validPlaylistId)));
            Assert.That(await db.Artists.CountAsync(), Is.EqualTo(3));
            Assert.That((await db.SpotifyTokens.SingleAsync()).ConnectionGeneration, Is.Not.EqualTo(Guid.Empty));

            var error = Assert.ThrowsAsync<PostgresException>(async () =>
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                     INSERT INTO "AccountArtistSource" ("Id", "AccountsId", "ArtistsId", "Kind", "LinkedPlaylistId")
                     VALUES ({Guid.NewGuid()}, {original.Id}, {manual.Id}, 'LinkedPlaylist', {crossAccountPlaylistId})
                     """));
            Assert.That(error?.SqlState, Is.EqualTo(PostgresErrorCodes.ForeignKeyViolation));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static Account CreateAccount(string name) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Email = $"{name}@example.com",
        PasswordHash = "test-hash"
    };

    private static LinkedPlaylist CreatePlaylist(Guid accountId, string id) => new()
    {
        AccountId = accountId,
        SpotifyId = id,
        Name = id,
        LinkedAt = DateTime.UtcNow
    };
}
