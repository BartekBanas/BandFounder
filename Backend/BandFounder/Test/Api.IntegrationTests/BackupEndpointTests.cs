using System.Net;
using System.Net.Http.Json;
using Api.IntegrationTests.Infrastructure;
using BandFounder.Application.Dtos.Backup;
using BandFounder.Domain.Entities;
using BandFounder.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Api.IntegrationTests;

[TestFixture]
public class BackupEndpointDisabledTests : IntegrationTestBase
{
    [TestCase("GET")]
    [TestCase("POST")]
    public async Task BackupEndpoint_WhenTrustedMaintenanceIsDisabled_ReturnsNotFound(
        string method)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/backup");
        if (method == "POST")
        {
            request.Content = JsonContent.Create(new
            {
                accounts = Array.Empty<object>(),
                artists = Array.Empty<object>()
            });
        }

        using var response = await Client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase("GET", "/api/backup?profilePictures=invalid")]
    [TestCase("POST", "/api/backup")]
    public async Task BackupEndpoint_WhenDisabled_ReturnsNotFoundBeforeModelBinding(
        string method, string url)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        using var response = await Client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}

[TestFixture]
public class BackupEndpointTrustedMaintenanceTests : IntegrationTestBase
{
    protected override bool TrustedBackupMaintenanceEnabled => true;

    [Test]
    public async Task RestoreBackup_WithVerificationTimestamp_PreservesTrustedValue()
    {
        var verifiedAt = new DateTime(2026, 8, 23, 20, 15, 0, DateTimeKind.Utc);

        var restoreResponse = await RestoreAccountAsync("verified", "verified@example.com", verifiedAt);

        Assert.That(restoreResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var account = await dbContext.Accounts.SingleAsync(
            candidate => candidate.Email == "verified@example.com");
        Assert.That(account.EmailVerifiedAt, Is.EqualTo(verifiedAt));

        var backupResponse = await Client.GetAsync("/api/backup");
        Assert.That(backupResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var backup = await ReadJsonAsync<BackupDto>(backupResponse);
        Assert.That(backup.Accounts.Single().EmailVerifiedAt, Is.EqualTo(verifiedAt));
    }

    [Test]
    public async Task RestoreBackup_WithoutVerificationTimestamp_RestoresUnverified()
    {
        var restoreResponse = await RestoreAccountAsync(
            "unverified",
            "unverified@example.com",
            emailVerifiedAt: null);

        Assert.That(restoreResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var account = await dbContext.Accounts.SingleAsync(
            candidate => candidate.Email == "unverified@example.com");
        Assert.That(account.EmailVerifiedAt, Is.Null);
    }

    [Test]
    public async Task BackupRoundTrip_PreservesSourcesForDifferentArtistsWithTheSameName()
    {
        const string manualArtistId = "artist-manual";
        const string playlistArtistId = "artist-playlist";
        const string playlistId = "37i9dQZF1DXcBWIGoYBM5M";
        using (var scope = Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
            var account = new Account
            {
                Id = Guid.NewGuid(),
                Name = "listener",
                Email = "listener@example.com",
                PasswordHash = "test-hash"
            };
            account.LinkedPlaylists.Add(new LinkedPlaylist
            {
                AccountId = account.Id,
                SpotifyId = playlistId,
                Name = "Road trip",
                LinkedAt = DateTime.UtcNow
            });
            account.HoldArtist(new Artist { Id = manualArtistId, Name = "Echo" }, ArtistSource.Manual());
            account.HoldArtist(
                new Artist { Id = playlistArtistId, Name = "Echo" },
                ArtistSource.FromLinkedPlaylist(playlistId));
            dbContext.Accounts.Add(account);
            await dbContext.SaveChangesAsync();
        }

        using var exportResponse = await Client.GetAsync("/api/backup");
        Assert.That(exportResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var backup = await ReadJsonAsync<BackupDto>(exportResponse);
        Assert.That(backup.Accounts.Single().ArtistLinks!.Select(link => link.ArtistId),
            Is.EquivalentTo(new[] { manualArtistId, playlistArtistId }));

        using var restoreScope = Services.CreateScope();
        var restoreDb = restoreScope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        await restoreDb.Accounts.ExecuteDeleteAsync();
        await restoreDb.Artists.ExecuteDeleteAsync();

        using var restoreResponse = await Client.PostAsJsonAsync("/api/backup", backup, JsonOptions);
        Assert.That(restoreResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            await restoreResponse.Content.ReadAsStringAsync());

        var restored = await restoreDb.Accounts
            .Include(account => account.LinkedPlaylists)
            .Include(account => account.ArtistLinks).ThenInclude(link => link.Sources)
            .Include(account => account.ArtistLinks).ThenInclude(link => link.Artist)
            .SingleAsync();
        var artistLinks = restored.ArtistLinks.ToDictionary(link => link.ArtistId);

        Assert.That(restored.LinkedPlaylists.Single().SpotifyId, Is.EqualTo(playlistId));
        Assert.That(artistLinks.Keys, Is.EquivalentTo(new[] { manualArtistId, playlistArtistId }));
        Assert.That(artistLinks.Values.Select(link => link.Artist.Name), Is.All.EqualTo("Echo"));
        Assert.That(artistLinks[manualArtistId].Sources.Single().ToSource(), Is.EqualTo(ArtistSource.Manual()));
        Assert.That(artistLinks[playlistArtistId].Sources.Single().ToSource(),
            Is.EqualTo(ArtistSource.FromLinkedPlaylist(playlistId)));
    }

    [Test]
    public async Task RestoreBackup_WithoutArtistIds_ResolvesRepeatedLegacyNames()
    {
        using var restoreResponse = await Client.PostAsJsonAsync("/api/backup", new
        {
            accounts = new[]
            {
                new
                {
                    name = "listener",
                    email = "listener@example.com",
                    musicianRoles = Array.Empty<string>(),
                    artists = new[] { "Echo", "Echo" }
                }
            },
            artists = new[] { new { id = "artist-echo", name = "Echo", genres = Array.Empty<string>() } }
        });
        Assert.That(restoreResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            await restoreResponse.Content.ReadAsStringAsync());

        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var link = await dbContext.AccountArtists.Include(link => link.Sources).SingleAsync();
        Assert.That(link.ArtistId, Is.EqualTo("artist-echo"));
        Assert.That(link.Sources.Single().ToSource(), Is.EqualTo(ArtistSource.Manual()));
    }

    [Test]
    public async Task RestoreBackup_WhenArtistSourceReferencesMissingPlaylist_RollsBackCatalogAndAccounts()
    {
        const string artistId = "backup-orphan-artist";
        using var response = await Client.PostAsJsonAsync("/api/backup", new
        {
            accounts = new[]
            {
                new
                {
                    name = "listener",
                    email = "listener@example.com",
                    musicianRoles = Array.Empty<string>(),
                    artists = Array.Empty<string>(),
                    artistLinks = new[]
                    {
                        new
                        {
                            artistId,
                            name = "Orphan",
                            sources = new[]
                            {
                                new { kind = "LinkedPlaylist", linkedPlaylistId = StubSpotifyPlaylists.Id(0) }
                            }
                        }
                    }
                }
            },
            artists = new[] { new { id = artistId, name = "Orphan", genres = Array.Empty<string>() } }
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("invalid artist source"));
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        Assert.That(await db.Artists.AnyAsync(artist => artist.Id == artistId), Is.False);
        Assert.That(await db.Accounts.AnyAsync(), Is.False);
        Assert.That(await db.AccountArtists.AnyAsync(), Is.False);
    }

    private Task<HttpResponseMessage> RestoreAccountAsync(
        string name,
        string email,
        DateTime? emailVerifiedAt)
    {
        return Client.PostAsJsonAsync("/api/backup", new
        {
            accounts = new[]
            {
                new
                {
                    name,
                    email,
                    emailVerifiedAt,
                    musicianRoles = Array.Empty<string>(),
                    artists = Array.Empty<string>()
                }
            },
            artists = Array.Empty<object>()
        });
    }
}
