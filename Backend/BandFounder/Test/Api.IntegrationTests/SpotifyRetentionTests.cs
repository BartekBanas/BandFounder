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
