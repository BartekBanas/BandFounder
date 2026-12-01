using Api.IntegrationTests.Infrastructure;
using BandFounder.Domain.Entities;
using BandFounder.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Api.IntegrationTests;

[TestFixture]
public class SpotifyPlaylistMigrationTests : IntegrationTestBase
{
    [Test]
    public async Task PlaylistSources_RejectAPlaylistLinkedToAnotherAccount()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var listener = CreateAccount("listener");
        var owner = CreateAccount("owner");
        const string playlistId = "37i9dQZF1DXcBWIGoYBM5M";
        owner.LinkedPlaylists.Add(new LinkedPlaylist
        {
            AccountId = owner.Id,
            SpotifyId = playlistId,
            Name = "Road trip"
        });
        var artist = new Artist { Id = "manual", Name = "Manual" };
        listener.HoldArtist(artist, ArtistSource.Manual());
        db.Accounts.AddRange(listener, owner);
        await db.SaveChangesAsync();

        var error = Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO "AccountArtistSource" ("Id", "AccountsId", "ArtistsId", "Kind", "LinkedPlaylistId")
                 VALUES ({Guid.NewGuid()}, {listener.Id}, {artist.Id}, 'LinkedPlaylist', {playlistId})
                 """));
        Assert.That(error?.SqlState, Is.EqualTo(PostgresErrorCodes.ForeignKeyViolation));
    }

    private static Account CreateAccount(string name) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Email = $"{name}@example.com",
        PasswordHash = "test-hash"
    };
}
