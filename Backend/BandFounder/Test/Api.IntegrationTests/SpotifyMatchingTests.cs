using System.Net.Http.Json;
using Api.IntegrationTests.Infrastructure;
using BandFounder.Api.Migrations;
using BandFounder.Application.Services;
using BandFounder.Domain.Entities;
using BandFounder.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace Api.IntegrationTests;

public class SpotifyMatchingTests : IntegrationTestBase
{
    [Test]
    public async Task LegacyImportsCannotMatchAndIndependentSelectionsStillDo()
    {
        var firstToken = await RegisterAsync("first", "first@example.com");
        var secondToken = await RegisterAsync("second", "second@example.com");
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var members = await db.Accounts.OrderBy(a => a.Name).ToListAsync();
        var first = members[0].Id;
        var second = members[1].Id;
        var manual = new Artist { Id = Guid.NewGuid().ToString(), Name = "Independent" };
        var enriched = new Artist
        {
            Id = Guid.NewGuid().ToString(), Name = "Shared", Popularity = 42,
            Genres = [new Genre { Name = "Imported genre" }]
        };
        var imported = new Artist { Id = "spotify-id", Name = "Imported" };
        members[0].Artists.AddRange([manual, enriched, imported]);
        members[1].Artists.AddRange([enriched, imported]);
        await db.SaveChangesAsync();

        // Run the upgrade on populated tables inside the disposable PostgreSQL fixture.
        var migration = new SeparateSpotifyImports { ActiveProvider = db.Database.ProviderName! };
        await db.Database.OpenConnectionAsync();
        foreach (var operation in migration.UpOperations.Cast<SqlOperation>())
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = operation.Sql;
            await command.ExecuteNonQueryAsync();
        }
        await db.Database.CloseConnectionAsync();
        db.ChangeTracker.Clear();
        Assert.That(await db.Artists.AnyAsync(a => a.Id == imported.Id), Is.False);
        Assert.That(await db.Genres.AnyAsync(g => g.Name == "Imported genre"), Is.False);
        Assert.That(await db.Accounts.SelectMany(a => a.Artists).Select(a => a.Name).SingleAsync(),
            Is.EqualTo("Independent"));
        var taste = scope.ServiceProvider.GetRequiredService<IMusicTasteService>();
        Assert.That(await taste.CompareMusicTasteAsync(first, second), Is.Zero);
        Assert.That(await taste.GetCommonArtists(first, second), Is.Empty);
        Assert.That(await taste.GetCommonGenres(first, second), Is.Empty);

        AuthenticateAs(firstToken);
        (await Client.PostAsJsonAsync($"/api/accounts/{first}/artists", "Shared")).EnsureSuccessStatusCode();
        AuthenticateAs(secondToken);
        (await Client.PostAsJsonAsync($"/api/accounts/{second}/artists", "Shared")).EnsureSuccessStatusCode();
        db.ChangeTracker.Clear();
        Assert.That(await taste.CompareMusicTasteAsync(first, second), Is.EqualTo(3));
        Assert.That(await taste.GetCommonArtists(first, second), Is.EqualTo(new[] { "Shared" }));
        Assert.That(await taste.GetCommonGenres(first, second), Is.Empty);
    }
}
