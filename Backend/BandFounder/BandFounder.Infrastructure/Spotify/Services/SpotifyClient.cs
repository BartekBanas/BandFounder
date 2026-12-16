using System.Text;
using System.Text.Json;
using BandFounder.Infrastructure.Spotify.Dto;
using BandFounder.Infrastructure.Spotify.Exceptions;

namespace BandFounder.Infrastructure.Spotify.Services;

public interface ISpotifyClient
{
    Task<SpotifyTokensResponse> RequestAccessTokenAsync(SpotifyConnectionDto dto, SpotifyAppCredentials spotifyAppCredentials);
    Task<SpotifyTokensResponse> RefreshTokenAsync(string refreshToken, SpotifyAppCredentials spotifyAppCredentials);
    Task<List<SpotifyArtistDto>> GetTopArtistsAsync(string accessToken, int limit, string timeRange = SpotifyTimeRange.Default);
    Task<List<SpotifyTrackDto>> GetTopTracksAsync(string accessToken, int limit, string timeRange = SpotifyTimeRange.Default);
    Task<List<SpotifyArtistDto>> GetFollowedArtistsAsync(string accessToken);
}

public class SpotifyClient : ISpotifyClient
{
    private const string SpotifyAccessTokenUrl = "https://accounts.spotify.com/api/token";
    private const string SpotifyTopArtistsUrl = "https://api.spotify.com/v1/me/top/artists";
    private const string SpotifyTopTracksUrl = "https://api.spotify.com/v1/me/top/tracks";
    private static readonly string SpotifyFollowedArtistsUrl = $"https://api.spotify.com/v1/me/following?type=artist&limit={SpotifyTimeRange.DisplayLimit}";

    public async Task<SpotifyTokensResponse> RequestAccessTokenAsync(SpotifyConnectionDto dto, SpotifyAppCredentials spotifyAppCredentials)
    {
        var client = new HttpClient();
        var request = new HttpRequestMessage(HttpMethod.Post, SpotifyAccessTokenUrl);

        var authHeader = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{spotifyAppCredentials.ClientId}:{spotifyAppCredentials.ClientSecret}"));

        request.Headers.Add("Authorization", $"Basic {authHeader}");

        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            { "grant_type", "authorization_code" },
            { "code", dto.AuthorizationCode },
            { "redirect_uri", dto.BaseFrontendAppUrl }
        });

        var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();

        var responseContent = await response.Content.ReadAsStringAsync();
        var spotifyTokens = JsonSerializer.Deserialize<SpotifyTokensResponse>(responseContent);

        if (spotifyTokens is null)
        {
            throw new FailedToFetchSpotifyTokenException("Failed to fetch Spotify token");
        }

        return spotifyTokens;
    }

    public async Task<SpotifyTokensResponse> RefreshTokenAsync(string refreshToken, SpotifyAppCredentials spotifyAppCredentials)
    {
        using var client = new HttpClient();
        var request = new HttpRequestMessage(HttpMethod.Post, SpotifyAccessTokenUrl);

        var authHeader = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{spotifyAppCredentials.ClientId}:{spotifyAppCredentials.ClientSecret}"));

        request.Headers.Add("Authorization", $"Basic {authHeader}");

        request.Content = new FormUrlEncodedContent([
            new KeyValuePair<string, string>("grant_type", "refresh_token"),
            new KeyValuePair<string, string>("refresh_token", refreshToken)
        ]);

        var response = await client.SendAsync(request);
        var responseContent = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            var errorResponse = JsonSerializer.Deserialize<SpotifyTokenErrorResponse>(responseContent);
            if (errorResponse?.Error == "invalid_grant")
            {
                throw new SpotifyRefreshTokenExpiredException();
            }

            throw new FailedToFetchSpotifyTokenException("Failed to refresh Spotify token");
        }

        var spotifyTokens = JsonSerializer.Deserialize<SpotifyTokensResponse>(responseContent);

        if (spotifyTokens is null)
        {
            throw new FailedToFetchSpotifyTokenException("Failed to refresh Spotify token");
        }

        return spotifyTokens;
    }

    public async Task<List<SpotifyArtistDto>> GetTopArtistsAsync(
        string accessToken,
        int limit,
        string timeRange = SpotifyTimeRange.Default)
    {
        using var client = new HttpClient();
        var normalizedRange = SpotifyTimeRange.Normalize(timeRange);
        var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{SpotifyTopArtistsUrl}?limit={limit}&time_range={normalizedRange}");
        request.Headers.Add("Authorization", $"Bearer {accessToken}");

        var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        var responseBody = await response.Content.ReadAsStringAsync();

        var responseDto = JsonSerializer.Deserialize<TopArtistsResponse>(responseBody) ?? throw new InvalidOperationException();

        return responseDto.Items;
    }

    public async Task<List<SpotifyTrackDto>> GetTopTracksAsync(
        string accessToken,
        int limit,
        string timeRange = SpotifyTimeRange.Default)
    {
        using var client = new HttpClient();
        var normalizedRange = SpotifyTimeRange.Normalize(timeRange);
        var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{SpotifyTopTracksUrl}?limit={limit}&time_range={normalizedRange}");
        request.Headers.Add("Authorization", $"Bearer {accessToken}");

        var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        var responseBody = await response.Content.ReadAsStringAsync();

        var responseDto = JsonSerializer.Deserialize<TopTracksResponse>(responseBody) ?? throw new InvalidOperationException();

        return responseDto.Items;
    }

    public async Task<List<SpotifyArtistDto>> GetFollowedArtistsAsync(string accessToken)
    {
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, SpotifyFollowedArtistsUrl);
        request.Headers.Add("Authorization", $"Bearer {accessToken}");
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var result = JsonSerializer.Deserialize<FollowedArtistsResponse>(await response.Content.ReadAsStringAsync())
            ?? throw new InvalidOperationException();
        return result.Artists.Items;
    }
}