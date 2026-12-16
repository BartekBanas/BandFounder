using BandFounder.Application.Dtos.Accounts;
using BandFounder.Application.Services;
using BandFounder.Infrastructure.Spotify;
using BandFounder.Infrastructure.Spotify.Dto;
using BandFounder.Infrastructure.Spotify.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BandFounder.Api.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api")]
public class SpotifyBrokerController : ControllerBase
{
    private readonly ISpotifyConnectionService _spotifyConnectionService;
    private readonly IAuthenticationService _authenticationService;

    public SpotifyBrokerController(
        ISpotifyConnectionService spotifyConnectionService,
        IAuthenticationService authenticationService)
    {
        _spotifyConnectionService = spotifyConnectionService;
        _authenticationService = authenticationService;
    }

    [HttpPost("spotify/authorization")]
    public async Task<IActionResult> BeginAuthorization(
        [FromServices] SpotifyAuthorization authorization,
        [FromServices] ISpotifyAppCredentialsService credentials)
    {
        var app = await credentials.LoadCredentials();
        var url = authorization.Begin(_authenticationService.GetUserId(), Request.Headers.Authorization.ToString(), app.ClientId);
        return Ok(new { url });
    }

    [HttpPost("spotify/tokens")]
    public async Task<IActionResult> ConnectToSpotify(
        [FromBody] SpotifyCallback callback, [FromServices] SpotifyAuthorization authorization)
    {
        var user = _authenticationService.GetUserId();
        var redirectUri = authorization.Consume(user, Request.Headers.Authorization.ToString(), callback.State);
        if (redirectUri is null) return BadRequest("Invalid or expired Spotify authorization.");
        if (string.IsNullOrWhiteSpace(callback.Code)) return NoContent();

        await _spotifyConnectionService.LinkAccountToSpotify(new SpotifyConnectionDto
        {
            AuthorizationCode = callback.Code,
            BaseFrontendAppUrl = redirectUri
        }, user);
        return Ok();
    }

    [HttpGet("spotify/connected")]
    public async Task<IActionResult> IsConnected()
    {
        return Ok(await _spotifyConnectionService.IsConnectedAsync(_authenticationService.GetUserId()));
    }

    [HttpGet("accounts/{accountId:guid}/artists/spotify/top")]
    public async Task<IActionResult> GetUsersSpotifyTopArtists(
        [FromRoute] Guid accountId,
        [FromQuery] string? timeRange = null,
        [FromQuery] int? limit = null)
    {
        if (accountId != _authenticationService.GetUserId())
        {
            return Forbid();
        }

        var resolvedLimit = SpotifyTimeRange.ClampLimit(limit, defaultLimit: 10);
        var artistDtoList = await _spotifyConnectionService.GetTopArtistsAsync(
            accountId,
            resolvedLimit,
            SpotifyTimeRange.Normalize(timeRange));
        var artists = artistDtoList.Take(resolvedLimit).Select(artist => new TopArtistDto
        {
            Id = artist.Id,
            Name = artist.Name,
            ImageUrl = artist.Images
                .OrderBy(image => Math.Abs((image.Width ?? 0) - 320))
                .FirstOrDefault()?.Url,
            Genres = artist.Genres
        }).ToList();

        return Ok(artists);
    }

    [HttpGet("accounts/{accountId:guid}/tracks/spotify/top")]
    public async Task<IActionResult> GetUsersSpotifyTopTracks(
        [FromRoute] Guid accountId,
        [FromQuery] string? timeRange = null,
        [FromQuery] int? limit = null)
    {
        if (accountId != _authenticationService.GetUserId())
        {
            return Forbid();
        }

        var resolvedLimit = SpotifyTimeRange.ClampLimit(limit);
        var trackDtoList = await _spotifyConnectionService.GetTopTracksAsync(
            accountId,
            resolvedLimit,
            SpotifyTimeRange.Normalize(timeRange));
        var tracks = trackDtoList.Take(resolvedLimit).Select(track => new TopTrackDto
        {
            Id = track.Id,
            Name = track.Name,
            ImageUrl = track.Album?.Images
                .OrderBy(image => Math.Abs((image.Width ?? 0) - 64))
                .FirstOrDefault()?.Url,
            ArtistNames = track.Artists.Select(artist => artist.Name).ToList()
        }).ToList();

        return Ok(tracks);
    }
    
    [HttpGet("accounts/{accountId:guid}/artists/spotify/followed")]
    public async Task<IActionResult> GetUsersSpotifyFollowedArtists([FromRoute] Guid accountId)
    {
        if (accountId != _authenticationService.GetUserId())
        {
            return Forbid();
        }

        var artistDtoList = await _spotifyConnectionService.GetFollowedArtistsAsync(accountId);
        var artists = artistDtoList.Take(SpotifyTimeRange.DisplayLimit).Select(artist => new TopArtistDto
        {
            Id = artist.Id,
            Name = artist.Name,
            ImageUrl = artist.Images.FirstOrDefault()?.Url
        }).ToList();

        return Ok(artists);
    }
}