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
    Task<List<SpotifyArtistDto>> GetTopArtistsAsync(
        Guid userId,
        int limit = SpotifyTimeRange.DisplayLimit,
        string timeRange = SpotifyTimeRange.Default);
    Task<List<SpotifyTrackDto>> GetTopTracksAsync(
        Guid userId,
        int limit = SpotifyTimeRange.DisplayLimit,
        string timeRange = SpotifyTimeRange.Default);
    Task<List<SpotifyArtistDto>> GetFollowedArtistsAsync(Guid userId);
}

public class SpotifyConnectionService(
    ISpotifyClient spotifyClient,
    IRepository<SpotifyTokens> spotifyTokensRepository,
    IRepository<Account> accountRepository,
    ISpotifyAppCredentialsService spotifyAppCredentialsService)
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

        return DateTime.UtcNow < spotifyTokens.ExpirationDate
            ? spotifyTokens.AccessToken
            : await RefreshTokenAsync(spotifyTokens);
    }

    private async Task<string> RefreshTokenAsync(SpotifyTokens tokens)
    {
        var spotifyAppCredentials = await spotifyAppCredentialsService.LoadCredentials();

        try
        {
            var refreshed = await spotifyClient.RefreshTokenAsync(tokens.RefreshToken, spotifyAppCredentials);
            tokens.AccessToken = refreshed.AccessToken;
            tokens.ExpirationDate = DateTime.UtcNow.AddSeconds(refreshed.ExpiresIn - 60);
            if (!string.IsNullOrEmpty(refreshed.RefreshToken))
            {
                tokens.RefreshToken = refreshed.RefreshToken;
            }

            await spotifyTokensRepository.SaveChangesAsync();
            return tokens.AccessToken;
        }
        catch (SpotifyRefreshTokenExpiredException)
        {
            await spotifyTokensRepository.DeleteOneAsync(tokens.AccountId);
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

    private async Task<T> ReadAsync<T>(Guid userId, Func<string, Task<T>> read)
    {
        var accessToken = await GetAccessTokenAsync(userId);
        try
        {
            return await read(accessToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            // An access token may have been revoked before its scheduled expiry.
            var tokens = await spotifyTokensRepository.GetOneAsync(userId)
                ?? throw new SpotifyAccountNotLinkedException();
            return await read(await RefreshTokenAsync(tokens));
        }
    }

    public async Task<List<SpotifyArtistDto>> GetTopArtistsAsync(
        Guid userId,
        int limit = SpotifyTimeRange.DisplayLimit,
        string timeRange = SpotifyTimeRange.Default)
    {
        return await ReadAsync(userId, accessToken => spotifyClient.GetTopArtistsAsync(
            accessToken,
            SpotifyTimeRange.ClampLimit(limit),
            SpotifyTimeRange.Normalize(timeRange)));
    }

    public async Task<List<SpotifyTrackDto>> GetTopTracksAsync(
        Guid userId,
        int limit = SpotifyTimeRange.DisplayLimit,
        string timeRange = SpotifyTimeRange.Default)
    {
        return await ReadAsync(userId, accessToken => spotifyClient.GetTopTracksAsync(
            accessToken,
            SpotifyTimeRange.ClampLimit(limit),
            SpotifyTimeRange.Normalize(timeRange)));
    }

    public async Task<List<SpotifyArtistDto>> GetFollowedArtistsAsync(Guid userId)
    {
        return await ReadAsync(userId, spotifyClient.GetFollowedArtistsAsync);
    }
}
