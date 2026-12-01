using System.Net;
using System.Net.Http.Json;
using Api.IntegrationTests.Infrastructure;
using BandFounder.Application.Dtos.Accounts;
using BandFounder.Application.Services;
using BandFounder.Domain.Entities;
using BandFounder.Domain.Repositories;
using BandFounder.Infrastructure;
using BandFounder.Infrastructure.Spotify;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Api.IntegrationTests;

[TestFixture]
public class SpotifyPlaylistLinkTests : IntegrationTestBase
{
    [Test]
    public async Task Link_TenthPlaylist_ReturnsLinked()
    {
        var token = await RegisterAsync("linktenth", "linktenth@example.com");
        AuthenticateAs(token);
        var me = await ReadJsonAsync<AccountDto>(await Client.GetAsync("/api/accounts/me"));
        var accountId = Guid.Parse(me.Id);
        await SeedLinkedPlaylistsAsync(accountId, count: LinkedPlaylist.MaxPerAccount - 1);

        var response = await Client.PostAsJsonAsync("/api/spotify/playlists/link", new
        {
            input = StubSpotifyPlaylists.Url(LinkedPlaylist.MaxPerAccount - 1)
        });
        var body = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
    }

    [Test]
    public async Task Link_TwoParallelRequestsAtCap_ReturnLinkedAndCapReached()
    {
        var token = await RegisterAsync("linkcap", "linkcap@example.com");
        AuthenticateAs(token);
        var me = await ReadJsonAsync<AccountDto>(await Client.GetAsync("/api/accounts/me"));
        var accountId = Guid.Parse(me.Id);

        await SeedLinkedPlaylistsAsync(accountId, count: LinkedPlaylist.MaxPerAccount - 1);

        var first = Client.PostAsJsonAsync("/api/spotify/playlists/link", new
        {
            input = StubSpotifyPlaylists.Url(LinkedPlaylist.MaxPerAccount - 1)
        });
        var second = Client.PostAsJsonAsync("/api/spotify/playlists/link", new
        {
            input = StubSpotifyPlaylists.Url(LinkedPlaylist.MaxPerAccount)
        });

        var responses = await Task.WhenAll(first, second);
        var statuses = responses.Select(response => response.StatusCode).ToArray();

        Assert.That(statuses, Is.EquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));

        var conflict = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
        var conflictBody = await conflict.Content.ReadAsStringAsync();
        Assert.That(conflictBody, Does.Contain(SpotifyPlaylistLinkErrors.CapReached));

        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var linkedCount = await dbContext.LinkedPlaylists.CountAsync(playlist => playlist.AccountId == accountId);
        Assert.That(linkedCount, Is.EqualTo(LinkedPlaylist.MaxPerAccount));
    }

    [Test]
    public async Task Unlink_DropsExclusiveArtistsAndKeepsMultiSourceArtists()
    {
        var token = await RegisterAsync("unlinkkeep", "unlinkkeep@example.com");
        AuthenticateAs(token);
        var me = await ReadJsonAsync<AccountDto>(await Client.GetAsync("/api/accounts/me"));
        var accountId = Guid.Parse(me.Id);
        var exclusivePlaylistId = StubSpotifyPlaylists.Id(0);
        var sharedPlaylistId = StubSpotifyPlaylists.Id(1);

        Assert.That((await Client.PostAsJsonAsync("/api/spotify/playlists/link", new
        {
            input = StubSpotifyPlaylists.Url(0)
        })).IsSuccessStatusCode, Is.True);
        Assert.That((await Client.PostAsJsonAsync("/api/spotify/playlists/link", new
        {
            input = StubSpotifyPlaylists.Url(1)
        })).IsSuccessStatusCode, Is.True);

        var sharedArtistId = StubSpotifyPlaylists.ArtistId(sharedPlaylistId);
        using (var scope = Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
            var account = await dbContext.Accounts
                .Include(item => item.Artists)
                .Include(item => item.ArtistLinks)
                .ThenInclude(link => link.Sources)
                .SingleAsync(item => item.Id == accountId);
            var shared = account.ArtistLinks.Single(link => link.ArtistId == sharedArtistId).Artist;
            account.HoldArtist(shared, ArtistSource.Manual());
            await dbContext.SaveChangesAsync();
        }

        var exclusiveResponse = await Client.DeleteAsync($"/api/spotify/playlists/{exclusivePlaylistId}");
        var sharedResponse = await Client.DeleteAsync($"/api/spotify/playlists/{sharedPlaylistId}");

        Assert.That(exclusiveResponse.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(sharedResponse.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));

        using (var scope = Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
            var account = await dbContext.Accounts
                .Include(item => item.Artists)
                .Include(item => item.ArtistLinks)
                .ThenInclude(link => link.Sources)
                .Include(item => item.LinkedPlaylists)
                .SingleAsync(item => item.Id == accountId);

            Assert.That(account.LinkedPlaylists, Is.Empty);
            Assert.That(account.ArtistLinks, Has.Count.EqualTo(1));
            Assert.That(account.ArtistLinks[0].ArtistId, Is.EqualTo(sharedArtistId));
            Assert.That(account.ArtistLinks[0].Sources.Select(source => source.ToSource()),
                Is.EquivalentTo(new[] { ArtistSource.Manual() }));
            Assert.That(account.Artists.Select(artist => artist.Id), Is.EquivalentTo(new[] { sharedArtistId }));
        }
    }

    [Test]
    public async Task Unlink_TwoConcurrentPlaylists_RemoveTheirLastSharedArtist()
    {
        const string playlistOnlyArtistId = "playlist-only";
        const string manualArtistId = "manual";
        var firstPlaylistId = StubSpotifyPlaylists.Id(0);
        var secondPlaylistId = StubSpotifyPlaylists.Id(1);
        await RegisterAsync("unlinkshared", "unlinkshared@example.com");

        using var blockerScope = Services.CreateScope();
        var blockerDb = blockerScope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var account = await blockerDb.Accounts.SingleAsync();
        await SeedLinkedPlaylistsAsync(account.Id, count: 2);
        var playlistOnlyArtist = new Artist { Id = playlistOnlyArtistId, Name = "Playlist only" };
        var manualArtist = new Artist { Id = manualArtistId, Name = "Manual too" };
        account.HoldArtist(playlistOnlyArtist, ArtistSource.FromLinkedPlaylist(firstPlaylistId));
        account.HoldArtist(playlistOnlyArtist, ArtistSource.FromLinkedPlaylist(secondPlaylistId));
        account.HoldArtist(manualArtist, ArtistSource.FromLinkedPlaylist(firstPlaylistId));
        account.HoldArtist(manualArtist, ArtistSource.Manual());
        await blockerDb.SaveChangesAsync();

        using var firstScope = Services.CreateScope();
        using var secondScope = Services.CreateScope();
        var firstDb = firstScope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        await firstDb.Database.OpenConnectionAsync();
        await secondDb.Database.OpenConnectionAsync();
        var firstPid = ((NpgsqlConnection)firstDb.Database.GetDbConnection()).ProcessID;
        var secondPid = ((NpgsqlConnection)secondDb.Database.GetDbConnection()).ProcessID;

        await using var blocker = await blockerDb.Database.BeginTransactionAsync();
        await blockerDb.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT "Id" FROM "Account" WHERE "Id" = {account.Id} FOR NO KEY UPDATE""");
        var first = firstScope.ServiceProvider.GetRequiredService<ISpotifyPlaylistLinkService>()
            .UnlinkAsync(account.Id, firstPlaylistId);
        var second = secondScope.ServiceProvider.GetRequiredService<ISpotifyPlaylistLinkService>()
            .UnlinkAsync(account.Id, secondPlaylistId);

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!await blockerDb.Database.SqlQuery<bool>(
                       $"""
                        SELECT cardinality(pg_blocking_pids({firstPid})) > 0
                           AND cardinality(pg_blocking_pids({secondPid})) > 0 AS "Value"
                        """).SingleAsync(timeout.Token))
            {
                await Task.Delay(10, timeout.Token);
            }
        }
        finally
        {
            await blocker.CommitAsync();
        }

        Assert.That(await Task.WhenAll(first, second), Is.All.True);
        Assert.That(await blockerDb.LinkedPlaylists.AnyAsync(), Is.False);
        var remaining = await blockerDb.AccountArtists.AsNoTracking().Include(link => link.Sources).SingleAsync();
        Assert.That(remaining.ArtistId, Is.EqualTo(manualArtistId));
        Assert.That(remaining.Sources.Single().ToSource(), Is.EqualTo(ArtistSource.Manual()));
        var profile = (await blockerScope.ServiceProvider.GetRequiredService<IMusicProfileProvider>()
            .GetProfilesAsync([account.Id]))[account.Id];
        Assert.That(profile.ArtistIds, Is.EqualTo(new[] { manualArtistId }));
    }

    [Test]
    public async Task Link_TwoAccountsImportingSamePlaylist_ShareOneCatalogEntry()
    {
        await RegisterAsync("firstlistener", "firstlistener@example.com");
        await RegisterAsync("secondlistener", "secondlistener@example.com");

        using var firstScope = Services.CreateScope();
        using var secondScope = Services.CreateScope();
        var db = firstScope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var accounts = await db.Accounts.Select(account => account.Id).ToListAsync();
        var playlistId = RandomPlaylistId();
        var first = firstScope.ServiceProvider.GetRequiredService<ISpotifyPlaylistLinkService>();
        var second = secondScope.ServiceProvider.GetRequiredService<ISpotifyPlaylistLinkService>();

        var results = await Task.WhenAll(first.LinkAsync(accounts[0], playlistId), second.LinkAsync(accounts[1], playlistId));

        Assert.That(results, Is.All.TypeOf<SpotifyPlaylistLinkResult.Linked>());
        using var verificationScope = Services.CreateScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var artist = await verificationDb.Artists.Include(artist => artist.Genres).SingleAsync();
        Assert.That(artist.Id, Is.EqualTo(StubSpotifyPlaylists.ArtistId(playlistId)));
        Assert.That(artist.Genres.Single().Name, Is.EqualTo(StubSpotifyPlaylists.GenreName(artist.Id).NormalizeName()));
        Assert.That(await verificationDb.AccountArtists.Select(link => link.AccountId).ToListAsync(),
            Is.EquivalentTo(accounts));
    }

    [Test]
    public async Task Link_WhenExistingPlaylistChangesDuringSpotifyRead_UsesCurrentPlaylistCount()
    {
        var token = await RegisterAsync("refreshlinks", "refreshlinks@example.com");
        AuthenticateAs(token);
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var accountId = await db.Accounts.Select(account => account.Id).SingleAsync();
        await SeedLinkedPlaylistsAsync(accountId, count: LinkedPlaylist.MaxPerAccount - 1);

        var reader = (StubSpotifyPlaylistReadService)Services.GetRequiredService<ISpotifyPlaylistReadService>();
        reader.BeforeReadAsync = async () =>
        {
            await db.LinkedPlaylists.Where(playlist => playlist.SpotifyId == StubSpotifyPlaylists.Id(0))
                .ExecuteDeleteAsync();
            db.LinkedPlaylists.Add(new LinkedPlaylist
            {
                AccountId = accountId,
                SpotifyId = StubSpotifyPlaylists.Id(40),
                Name = "Replacement",
                LinkedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        };

        try
        {
            using var response = await Client.PostAsJsonAsync("/api/spotify/playlists/link", new
            {
                input = StubSpotifyPlaylists.Url(41)
            });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        }
        finally
        {
            reader.BeforeReadAsync = null;
        }

        Assert.That(await db.LinkedPlaylists.CountAsync(), Is.EqualTo(LinkedPlaylist.MaxPerAccount));
    }

    [Test]
    public async Task Unlink_UnknownPlaylist_ReturnsNotFound()
    {
        var token = await RegisterAsync("unlink404", "unlink404@example.com");
        AuthenticateAs(token);

        var response = await Client.DeleteAsync($"/api/spotify/playlists/{StubSpotifyPlaylists.Id(0)}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task ClearProfile_RemovesLinkedPlaylistsAndArtistSources()
    {
        var token = await RegisterAsync("clearplaylists", "clearplaylists@example.com");
        AuthenticateAs(token);
        var me = await ReadJsonAsync<AccountDto>(await Client.GetAsync("/api/accounts/me"));
        var accountId = Guid.Parse(me.Id);

        Assert.That((await Client.PostAsJsonAsync("/api/spotify/playlists/link", new
        {
            input = StubSpotifyPlaylists.Url(0)
        })).IsSuccessStatusCode, Is.True);
        Assert.That((await Client.PostAsJsonAsync("/api/spotify/playlists/link", new
        {
            input = StubSpotifyPlaylists.Url(1)
        })).IsSuccessStatusCode, Is.True);

        var response = await Client.PostAsync("/api/accounts/clearProfile", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var account = await dbContext.Accounts
            .Include(item => item.Artists)
            .Include(item => item.ArtistLinks)
            .ThenInclude(link => link.Sources)
            .Include(item => item.LinkedPlaylists)
            .SingleAsync(item => item.Id == accountId);

        Assert.That(account.LinkedPlaylists, Is.Empty);
        Assert.That(account.ArtistLinks, Is.Empty);
        Assert.That(account.Artists, Is.Empty);
        Assert.That(await dbContext.AccountArtists.AnyAsync(link => link.AccountId == accountId), Is.False);
    }

    [Test]
    public async Task Link_WhenPersistFailsAfterCatalogWrites_RollsBackArtistAndGenre()
    {
        var token = await RegisterAsync("linkrollback", "linkrollback@example.com");
        AuthenticateAs(token);

        var playlistId = RandomPlaylistId();
        var artistId = StubSpotifyPlaylists.ArtistId(playlistId);
        var genreName = StubSpotifyPlaylists.GenreName(artistId).NormalizeName();

        LinkedPlaylistPersistFault.FailNextLinkedPlaylistSave();

        var response = await Client.PostAsJsonAsync("/api/spotify/playlists/link", new
        {
            input = $"https://open.spotify.com/playlist/{playlistId}"
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        Assert.That(await dbContext.Artists.AnyAsync(artist => artist.Id == artistId), Is.False);
        Assert.That(await dbContext.Genres.AnyAsync(genre => genre.Name == genreName), Is.False);
        Assert.That(await dbContext.LinkedPlaylists.AnyAsync(), Is.False);
    }

    private async Task SeedLinkedPlaylistsAsync(Guid accountId, int count)
    {
        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var account = await dbContext.Accounts.SingleAsync(item => item.Id == accountId);
        for (var i = 0; i < count; i++)
        {
            dbContext.LinkedPlaylists.Add(new LinkedPlaylist
            {
                AccountId = accountId,
                Account = account,
                SpotifyId = StubSpotifyPlaylists.Id(i),
                Name = $"Existing {i}",
                LinkedAt = DateTime.UtcNow
            });
        }

        await dbContext.SaveChangesAsync();
    }

    private static string RandomPlaylistId()
    {
        const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        return string.Create(SpotifyPlaylistId.Length, alphabet, static (span, chars) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = chars[Random.Shared.Next(chars.Length)];
            }
        });
    }
}
