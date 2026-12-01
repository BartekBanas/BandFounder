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
        var spotifyAppCredentials = await spotifyAppCredentialsService.LoadCredentials();

        var tokensResponse = await spotifyClient.RequestAccessTokenAsync(dto, spotifyAppCredentials);

        var tokensDto = new SpotifyTokensDto
        {
            AccessToken = tokensResponse.AccessToken,
            RefreshToken = tokensResponse.RefreshToken,
            ExpirationDate = DateTime.UtcNow.AddSeconds(tokensResponse.ExpiresIn - 10)
        };

        await UpsertSpotifyTokens(tokensDto, userId);
        await SaveRelevantArtists(userId);
    }

    public async Task CreateSpotifyTokens(SpotifyTokensDto spotifyTokens, Guid userId)
    {
        var account = await accountRepository.GetOneRequiredAsync(userId);

        var existingTokens = await spotifyTokensRepository.GetOneAsync(userId);
        if (existingTokens is not null)
        {
            throw new SpotifyAccountAlreadyConnectedException();
        }

        var newSpotifyTokens = new SpotifyTokens
        {
            AccountId = account.Id,
            AccessToken = spotifyTokens.AccessToken,
            RefreshToken = spotifyTokens.RefreshToken,
            ExpirationDate = spotifyTokens.ExpirationDate,
            Account = account
        };

        await spotifyTokensRepository.CreateAsync(newSpotifyTokens);
        await spotifyTokensRepository.SaveChangesAsync();
    }

    public async Task<SpotifyTokensDto> GetSpotifyTokens(Guid userId)
    {
        var spotifyTokens = await spotifyTokensRepository.GetOneAsync(userId);
        if (spotifyTokens is null)
        {
            throw new SpotifyAccountNotLinkedException();
        }

        return spotifyTokens.ToDto();
    }

    public async Task<string> GetAccessTokenAsync(Guid userId)
    {
        var spotifyTokens = await spotifyTokensRepository.GetOneAsync(userId);
        if (spotifyTokens is null)
        {
            throw new SpotifyAccountNotLinkedException();
        }

        // Check if the stored token is still valid
        if (DateTime.UtcNow < spotifyTokens.ExpirationDate)
        {
            return spotifyTokens.AccessToken;
        }
        else
        {
            return await RefreshTokenAsync(userId, spotifyTokens.RefreshToken);
        }
    }

    private async Task<string> RefreshTokenAsync(Guid userId, string refreshToken)
    {
        var spotifyAppCredentials = await spotifyAppCredentialsService.LoadCredentials();

        try
        {
            var refreshedTokens = await spotifyClient.RefreshTokenAsync(refreshToken, spotifyAppCredentials);

            await UpdateRefreshedAccessTokenAsync(userId, refreshedTokens.AccessToken, refreshedTokens.ExpiresIn);

            if (!string.IsNullOrEmpty(refreshedTokens.RefreshToken))
            {
                var spotifyTokens = await spotifyTokensRepository.GetOneRequiredAsync(userId);
                spotifyTokens.RefreshToken = refreshedTokens.RefreshToken;
                await spotifyTokensRepository.SaveChangesAsync();
            }

            return refreshedTokens.AccessToken;
        }
        catch (SpotifyRefreshTokenExpiredException)
        {
            await spotifyTokensRepository.DeleteOneAsync(userId);
            await spotifyTokensRepository.SaveChangesAsync();
            throw new SpotifyReauthorizationRequiredException();
        }
    }

    private async Task UpsertSpotifyTokens(SpotifyTokensDto spotifyTokens, Guid userId)
    {
        var existingTokens = await spotifyTokensRepository.GetOneAsync(userId);
        if (existingTokens is not null)
        {
            existingTokens.AccessToken = spotifyTokens.AccessToken;
            existingTokens.RefreshToken = spotifyTokens.RefreshToken;
            existingTokens.ExpirationDate = spotifyTokens.ExpirationDate;
            await spotifyTokensRepository.SaveChangesAsync();
            return;
        }

        var account = await accountRepository.GetOneRequiredAsync(userId);

        var newSpotifyTokens = new SpotifyTokens
        {
            AccountId = account.Id,
            AccessToken = spotifyTokens.AccessToken,
            RefreshToken = spotifyTokens.RefreshToken,
            ExpirationDate = spotifyTokens.ExpirationDate,
            Account = account
        };

        await spotifyTokensRepository.CreateAsync(newSpotifyTokens);
        await spotifyTokensRepository.SaveChangesAsync();
    }

    private async Task UpdateRefreshedAccessTokenAsync(Guid userId, string accessToken, int duration)
    {
        var spotifyTokens = await spotifyTokensRepository.GetOneRequiredAsync(userId);

        spotifyTokens.AccessToken = accessToken;
        spotifyTokens.ExpirationDate = DateTime.UtcNow.AddSeconds(duration - 60);

        await spotifyTokensRepository.SaveChangesAsync();
    }

    public async Task<List<SpotifyArtistDto>> SaveRelevantArtists(Guid userId)
    {
        var userArtists = await RetrieveSpotifyUsersArtistsAsync(userId);
        var artistData = userArtists.Select(artist => ArtistData.FromSpotify(artist.Id, artist.Name) with
        {
            Genres = artist.Genres,
            Popularity = artist.Popularity
        }).ToList();
        var savedArtists = new List<SpotifyArtistDto>();
        var enrichedArtistIds = new HashSet<string>();

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            var account = await accountRepository.GetOneRequiredAsync(
                key: userId,
                keyPropertyName: nameof(Account.Id),
                includeProperties: [nameof(Account.Artists), nameof(Account.ArtistLinks), "ArtistLinks.Sources"]);
            var results = await artistRepository.GetOrCreateManyAsync(genreRepository, artistData);

            foreach (var (artistDto, result) in userArtists.Zip(results))
            {
                if (result.GenresAdded)
                {
                    enrichedArtistIds.Add(result.Artist.Id);
                }

                if (account.HoldArtist(result.Artist, ArtistSource.SpotifySignIn()))
                {
                    savedArtists.Add(artistDto);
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

    public async Task<List<SpotifyArtistDto>> RetrieveSpotifyUsersArtistsAsync(Guid userId)
    {
        var topArtists = await GetTopArtistsAsync(userId);
        var followedArtists = await GetFollowedArtistsAsync(userId);

        return topArtists.Concat(followedArtists).DistinctBy(artist => artist.Id).ToList();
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
