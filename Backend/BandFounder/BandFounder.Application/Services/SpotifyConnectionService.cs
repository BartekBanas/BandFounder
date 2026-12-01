using BandFounder.Domain.Entities;
using BandFounder.Domain.Repositories;
using BandFounder.Infrastructure.Spotify;
using BandFounder.Infrastructure.Spotify.Dto;
using BandFounder.Infrastructure.Spotify.Exceptions;
using BandFounder.Infrastructure.Spotify.Services;

namespace BandFounder.Application.Services;

public interface ISpotifyConnectionService
{
    Task LinkAccountToSpotify(SpotifyConnectionDto dto, Guid userId);
    Task CreateSpotifyTokens(SpotifyTokensDto spotifyTokens, Guid userId);
    Task<SpotifyTokensDto> GetSpotifyTokens(Guid userId);
    Task<string> GetAccessTokenAsync(Guid userId);
    Task<List<SpotifyArtistDto>> SaveRelevantArtists(Guid userId);
    Task<List<SpotifyArtistDto>> GetTopArtistsAsync(
        Guid userId,
        int limit = 50,
        string timeRange = SpotifyTimeRange.Default);
    Task<List<SpotifyTrackDto>> GetTopTracksAsync(
        Guid userId,
        int limit = 50,
        string timeRange = SpotifyTimeRange.Default);
    Task<List<SpotifyArtistDto>> GetFollowedArtistsAsync(Guid userId);
}

public class SpotifyConnectionService(
    ISpotifyClient spotifyClient,
    IRepository<SpotifyTokens> spotifyTokensRepository,
    IRepository<Artist> artistRepository,
    IRepository<Account> accountRepository,
    IRepository<Genre> genreRepository,
    ISpotifyAppCredentialsService spotifyAppCredentialsService,
    IMusicProfileProvider musicProfileProvider,
    IUnitOfWork unitOfWork)
    : ISpotifyConnectionService
{
    public async Task LinkAccountToSpotify(SpotifyConnectionDto dto, Guid userId)
    {
        var appCredentials = await spotifyAppCredentialsService.LoadCredentials();
        var response = await spotifyClient.RequestAccessTokenAsync(dto, appCredentials);
        var credentials = new SpotifyTokensDto
        {
            AccessToken = response.AccessToken,
            RefreshToken = response.RefreshToken,
            ExpirationDate = DateTime.UtcNow.AddSeconds(response.ExpiresIn - 10)
        };
        var artists = await RetrieveArtistsAsync(credentials.AccessToken);

        await SaveArtistsAsync(userId, artists, account => ConnectAsync(account, credentials));
    }

    public Task CreateSpotifyTokens(SpotifyTokensDto spotifyTokens, Guid userId) =>
        unitOfWork.ExecuteForAccountAsync(userId, async () =>
        {
            var account = await accountRepository.GetOneRequiredAsync(
                userId, includeProperties: nameof(Account.SpotifyTokens));
            if (account.SpotifyTokens is not null)
            {
                throw new SpotifyAccountAlreadyConnectedException();
            }

            await ConnectAsync(account, spotifyTokens);
            await spotifyTokensRepository.SaveChangesAsync();
        });

    public async Task<SpotifyTokensDto> GetSpotifyTokens(Guid userId) =>
        (await ReadTokensAsync(userId)).ToDto();

    public async Task<string> GetAccessTokenAsync(Guid userId) =>
        (await GetUsableTokensAsync(userId)).AccessToken;

    private async Task<SpotifyTokens> GetUsableTokensAsync(Guid userId)
    {
        var tokens = await ReadTokensAsync(userId);
        return DateTime.UtcNow < tokens.ExpirationDate ? tokens : await RefreshTokenAsync(tokens);
    }

    private async Task<SpotifyTokens> ReadTokensAsync(Guid userId)
    {
        var tokens = await spotifyTokensRepository.QueryAsync(query => query.Where(token => token.AccountId == userId));
        return tokens.SingleOrDefault() ?? throw new SpotifyAccountNotLinkedException();
    }

    private async Task<SpotifyTokens> RefreshTokenAsync(SpotifyTokens snapshot)
    {
        var appCredentials = await spotifyAppCredentialsService.LoadCredentials();
        SpotifyTokensResponse? response;
        try
        {
            response = await spotifyClient.RefreshTokenAsync(snapshot.RefreshToken, appCredentials);
        }
        catch (SpotifyRefreshTokenExpiredException)
        {
            response = null;
        }

        SpotifyTokens? usableTokens = null;
        await unitOfWork.ExecuteForAccountAsync(snapshot.AccountId, async () =>
        {
            var current = RequireConnection(
                await spotifyTokensRepository.GetOneAsync(snapshot.AccountId), snapshot.ConnectionGeneration);

            usableTokens = current;
            if (current.RefreshToken != snapshot.RefreshToken ||
                current.AccessToken != snapshot.AccessToken ||
                current.ExpirationDate != snapshot.ExpirationDate)
            {
                return;
            }

            if (response is null)
            {
                await spotifyTokensRepository.DeleteOneAsync(snapshot.AccountId);
                usableTokens = null;
            }
            else
            {
                current.AccessToken = response.AccessToken;
                current.ExpirationDate = DateTime.UtcNow.AddSeconds(response.ExpiresIn - 60);
                if (!string.IsNullOrEmpty(response.RefreshToken))
                {
                    current.RefreshToken = response.RefreshToken;
                }
            }

            await spotifyTokensRepository.SaveChangesAsync();
        });

        return usableTokens ?? throw new SpotifyReauthorizationRequiredException();
    }

    private async Task ConnectAsync(Account account, SpotifyTokensDto credentials)
    {
        if (account.SpotifyTokens is { } current)
        {
            current.ConnectionGeneration = Guid.NewGuid();
            current.AccessToken = credentials.AccessToken;
            current.RefreshToken = credentials.RefreshToken;
            current.ExpirationDate = credentials.ExpirationDate;
            return;
        }

        await spotifyTokensRepository.CreateAsync(new SpotifyTokens
        {
            AccountId = account.Id,
            Account = account,
            AccessToken = credentials.AccessToken,
            RefreshToken = credentials.RefreshToken,
            ExpirationDate = credentials.ExpirationDate
        });
    }

    public async Task<List<SpotifyArtistDto>> SaveRelevantArtists(Guid userId)
    {
        var tokens = await GetUsableTokensAsync(userId);
        var generation = tokens.ConnectionGeneration;
        var artists = await RetrieveArtistsAsync(tokens.AccessToken);
        return await SaveArtistsAsync(userId, artists, account =>
        {
            RequireConnection(account.SpotifyTokens, generation);
            return Task.CompletedTask;
        });
    }

    private async Task<List<SpotifyArtistDto>> SaveArtistsAsync(
        Guid userId, List<SpotifyArtistDto> artists, Func<Account, Task> prepareConnection)
    {
        var artistData = artists.Select(artist => ArtistData.FromSpotify(artist.Id, artist.Name) with
        {
            Genres = artist.Genres,
            Popularity = artist.Popularity
        }).ToList();
        List<SpotifyArtistDto> savedArtists = [];
        HashSet<string> enrichedArtistIds = [];

        await unitOfWork.ExecuteForAccountAsync(userId, async () =>
        {
            var account = await accountRepository.GetOneRequiredAsync(
                key: userId,
                keyPropertyName: nameof(Account.Id),
                includeProperties: ["ArtistLinks.Sources", nameof(Account.SpotifyTokens)]);
            await prepareConnection(account);
            await unitOfWork.LockArtistCatalogAsync();
            var results = await artistRepository.GetOrCreateManyAsync(genreRepository, artistData);

            // A retry builds its own results from the new account and catalog state.
            savedArtists = [];
            enrichedArtistIds = [];
            foreach (var (artist, result) in artists.Zip(results))
            {
                if (result.GenresAdded)
                {
                    enrichedArtistIds.Add(result.Artist.Id);
                }

                if (account.HoldArtist(result.Artist, ArtistSource.SpotifySignIn()))
                {
                    savedArtists.Add(artist);
                }
            }

            await accountRepository.SaveChangesAsync();
        });

        musicProfileProvider.Invalidate(userId);
        if (enrichedArtistIds.Count > 0)
        {
            await musicProfileProvider.InvalidateForArtistsAsync(enrichedArtistIds);
        }

        return savedArtists;
    }

    private static SpotifyTokens RequireConnection(SpotifyTokens? tokens, Guid generation) =>
        tokens is not null && tokens.ConnectionGeneration == generation
            ? tokens
            : throw new SpotifyAccountNotLinkedException();

    private async Task<List<SpotifyArtistDto>> RetrieveArtistsAsync(string accessToken)
    {
        var artistLists = await Task.WhenAll(
            spotifyClient.GetTopArtistsAsync(accessToken, 50, SpotifyTimeRange.Default),
            spotifyClient.GetFollowedArtistsAsync(accessToken));
        return artistLists.SelectMany(artists => artists).DistinctBy(artist => artist.Id).ToList();
    }

    public async Task<List<SpotifyArtistDto>> GetTopArtistsAsync(
        Guid userId,
        int limit = 50,
        string timeRange = SpotifyTimeRange.Default)
    {
        var accessToken = await GetAccessTokenAsync(userId);
        return await spotifyClient.GetTopArtistsAsync(
            accessToken,
            SpotifyTimeRange.ClampLimit(limit),
            SpotifyTimeRange.Normalize(timeRange));
    }

    public async Task<List<SpotifyTrackDto>> GetTopTracksAsync(
        Guid userId,
        int limit = 50,
        string timeRange = SpotifyTimeRange.Default)
    {
        var accessToken = await GetAccessTokenAsync(userId);
        return await spotifyClient.GetTopTracksAsync(
            accessToken,
            SpotifyTimeRange.ClampLimit(limit),
            SpotifyTimeRange.Normalize(timeRange));
    }

    public async Task<List<SpotifyArtistDto>> GetFollowedArtistsAsync(Guid userId)
    {
        var accessToken = await GetAccessTokenAsync(userId);
        return await spotifyClient.GetFollowedArtistsAsync(accessToken);
    }
}
