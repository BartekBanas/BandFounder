using Api.IntegrationTests.Infrastructure;
using BandFounder.Api.BackgroundServices;
using BandFounder.Domain.Entities;
using BandFounder.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Api.IntegrationTests;

public class SpotifyRetentionTests : IntegrationTestBase
{
    [Test]
    public async Task DisconnectDeletesOnlyTheSignedInGrantAndPreservesManualPicks()
    {
        var token = await RegisterAsync("listener", "listener@example.com");
        await RegisterAsync("second", "second@example.com");
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var accounts = await db.Accounts.ToListAsync();
        foreach (var member in accounts)
        {
            member.SpotifyTokens = new SpotifyTokens
            {
                AccountId = member.Id, AccessToken = "test", RefreshToken = "test",
                ExpirationDate = DateTime.UtcNow.AddHours(1)
            };
        }
        var listener = accounts.Single(a => a.Name == "listener");
        listener.Artists.Add(new Artist { Id = Guid.NewGuid().ToString(), Name = "Manual" });
        await db.SaveChangesAsync();
        AuthenticateAs(token);
        Assert.That(await Client.GetStringAsync("/api/spotify/connected"), Is.EqualTo("true"));
        (await Client.DeleteAsync("/api/accounts/spotify")).EnsureSuccessStatusCode();
        (await Client.DeleteAsync("/api/accounts/spotify")).EnsureSuccessStatusCode();
        Assert.That(await Client.GetStringAsync("/api/spotify/connected"), Is.EqualTo("false"));
        Assert.That(await db.SpotifyTokens.Select(s => s.AccountId).SingleAsync(), Is.Not.EqualTo(listener.Id));
        Assert.That(await db.Accounts.Where(a => a.Id == listener.Id).SelectMany(a => a.Artists)
            .Select(a => a.Name).SingleAsync(), Is.EqualTo("Manual"));
    }

    [Test]
    public async Task InactiveAccountLosesStaleGrantButKeepsIndependentArtists()
    {
        await RegisterAsync("listener", "listener@example.com");
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var account = await db.Accounts.SingleAsync();
        account.Artists.Add(new Artist { Id = Guid.NewGuid().ToString(), Name = "Manual" });
        account.SpotifyTokens = new SpotifyTokens
        {
            AccountId = account.Id, AccessToken = "old", RefreshToken = "old",
            ExpirationDate = DateTime.UtcNow.AddDays(-4)
        };
        await db.SaveChangesAsync();

        var worker = ActivatorUtilities.CreateInstance<SpotifyRetentionWorker>(Services);
        await worker.CheckConnectionsAsync(CancellationToken.None);

        Assert.That(await db.SpotifyTokens.AnyAsync(), Is.False);
        Assert.That(await db.Accounts.SelectMany(a => a.Artists).CountAsync(), Is.EqualTo(1));
    }
}
