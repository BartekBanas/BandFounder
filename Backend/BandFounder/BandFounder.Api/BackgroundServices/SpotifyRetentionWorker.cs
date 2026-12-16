using BandFounder.Application.Services;
using BandFounder.Infrastructure;
using BandFounder.Infrastructure.Spotify.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace BandFounder.Api.BackgroundServices;

public sealed class SpotifyRetentionWorker(
    IServiceScopeFactory scopes, ILogger<SpotifyRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await CheckConnectionsAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Spotify retention check failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task CheckConnectionsAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BandFounderDbContext>();
        var now = DateTime.UtcNow;
        // Bound retention even during a prolonged outage. Normal tokens last one hour.
        await db.SpotifyTokens.Where(t => t.ExpirationDate < now.AddDays(-3))
            .ExecuteDeleteAsync(cancellationToken);
        var due = await db.SpotifyTokens.Where(t => t.ExpirationDate < now.AddDays(-1))
            .OrderBy(t => t.ExpirationDate).Select(t => t.AccountId).ToListAsync(cancellationToken);

        foreach (var id in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var check = scopes.CreateScope();
            try
            {
                // Check the grant only. Never fetch listening data in the background.
                await check.ServiceProvider.GetRequiredService<ISpotifyConnectionService>()
                    .GetAccessTokenAsync(id);
            }
            catch (SpotifyReauthorizationRequiredException) { } // Rejected grant was deleted.
            catch (SpotifyAccountNotLinkedException) { } // Disconnected during the check.
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not verify Spotify grant, will retry next hour");
            }
        }
    }
}
