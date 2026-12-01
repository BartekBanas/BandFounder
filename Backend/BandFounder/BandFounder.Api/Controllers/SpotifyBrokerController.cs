using BandFounder.Application.Dtos.Accounts;
using BandFounder.Application.Dtos.Spotify;
using BandFounder.Application.Services;
using BandFounder.Infrastructure.Spotify;
using BandFounder.Infrastructure.Spotify.Dto;
using BandFounder.Infrastructure.Spotify.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BandFounder.Api.Controllers;

[Route("api")]
public class SpotifyBrokerController : ControllerBase
{
    private readonly ISpotifyConnectionService _spotifyConnectionService;
    private readonly ISpotifyPlaylistReadService _spotifyPlaylistReadService;
    private readonly ISpotifyPlaylistLinkService _spotifyPlaylistLinkService;
    private readonly IAuthenticationService _authenticationService;

    public SpotifyBrokerController(
        ISpotifyConnectionService spotifyConnectionService,
        ISpotifyPlaylistReadService spotifyPlaylistReadService,
        ISpotifyPlaylistLinkService spotifyPlaylistLinkService,
        IAuthenticationService authenticationService)
    {
        _spotifyConnectionService = spotifyConnectionService;
        _spotifyPlaylistReadService = spotifyPlaylistReadService;
        _spotifyPlaylistLinkService = spotifyPlaylistLinkService;
        _authenticationService = authenticationService;
    }

    [HttpGet("spotify/app/clientId")]
    public async Task<IActionResult> GetSpotifyAppCredentials()
    {
        var appCredentialsService = new SpotifyAppCredentialsService();
        var credentials = await appCredentialsService.LoadCredentials();

        return Ok(credentials.ClientId);
    }
    
    [Authorize]
    [HttpPost("spotify/tokens")]
    public async Task<IActionResult> ConnectToSpotify([FromBody] SpotifyConnectionDto dto)
    {
        var userId = _authenticationService.GetUserId();
        
        await _spotifyConnectionService.LinkAccountToSpotify(dto, userId);

        return Ok();
    }
    
    [Authorize]
    [Obsolete("Use /spotify/tokens instead. This endpoint is for development purposes only.")]
    [HttpPost("spotify/tokens/manual")]
    public async Task<IActionResult> AddSpotifyTokens([FromBody] SpotifyTokensDto dto)
    {
        await _spotifyConnectionService.CreateSpotifyTokens(dto, _authenticationService.GetUserId());

        return Ok();
    }
    
    [Authorize]
    [HttpGet("spotify/tokens")]
    public async Task<IActionResult> GetSpotifyTokens()
    {
        var userId = _authenticationService.GetUserId();

        var credentialsDto = await _spotifyConnectionService.GetSpotifyTokens(userId);

        return Ok(credentialsDto);
    }
    
    [Authorize]
    [HttpPost("spotify/update-artists")]
    public async Task<IActionResult> UpdateArtistsFromSpotify()
    {
        var userId = _authenticationService.GetUserId();
        
        var newlyAddedArtists = await _spotifyConnectionService.SaveRelevantArtists(userId);

        return Ok(newlyAddedArtists);
    }
    
    [Authorize]
    [HttpGet("accounts/{accountId:guid}/artists/spotify/top")]
    public async Task<IActionResult> GetUsersSpotifyTopArtists(
        [FromRoute] Guid accountId,
        [FromQuery] string? timeRange = null,
        [FromQuery] int? limit = null)
    {
        var resolvedLimit = SpotifyTimeRange.ClampLimit(limit, defaultLimit: 10);
        var artistDtoList = await _spotifyConnectionService.GetTopArtistsAsync(
            accountId,
            resolvedLimit,
            SpotifyTimeRange.Normalize(timeRange));
        var artists = artistDtoList.Select(artist => new TopArtistDto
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

    [Authorize]
    [HttpGet("accounts/{accountId:guid}/tracks/spotify/top")]
    public async Task<IActionResult> GetUsersSpotifyTopTracks(
        [FromRoute] Guid accountId,
        [FromQuery] string? timeRange = null,
        [FromQuery] int? limit = null)
    {
        var resolvedLimit = SpotifyTimeRange.ClampLimit(limit, defaultLimit: 50);
        var trackDtoList = await _spotifyConnectionService.GetTopTracksAsync(
            accountId,
            resolvedLimit,
            SpotifyTimeRange.Normalize(timeRange));
        var tracks = trackDtoList.Select(track => new TopTrackDto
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
    
    [Authorize]
    [HttpGet("accounts/{accountId:guid}/artists/spotify/followed")]
    public async Task<IActionResult> GetUsersSpotifyFollowedArtists([FromRoute] Guid accountId)
    {
        var artistDtoList = await _spotifyConnectionService.GetFollowedArtistsAsync(accountId);
        var artists = artistDtoList.Select(artist => artist.Name).ToList();

        return Ok(artists);
    }

    [Authorize]
    [HttpPost("spotify/playlists/read")]
    public async Task<IActionResult> ReadPublicPlaylist([FromBody] ReadSpotifyPlaylistRequest request)
    {
        var result = await _spotifyPlaylistReadService.ReadAsync(SpotifyPlaylistParser.Parse(request.Input));
        return result switch
        {
            SpotifyPlaylistReadResult.Success success => Ok(success.Playlist),
            SpotifyPlaylistReadResult.NotReadable => NotFound(SpotifyPlaylistReadErrors.NotReadable),
            SpotifyPlaylistReadResult.InvalidInput => BadRequest(SpotifyPlaylistReadErrors.InvalidInput),
        };
    }

    [Authorize]
    [HttpPost("spotify/playlists/link")]
    public async Task<IActionResult> LinkPublicPlaylist([FromBody] ReadSpotifyPlaylistRequest request)
    {
        var userId = _authenticationService.GetUserId();
        var result = await _spotifyPlaylistLinkService.LinkAsync(userId, request.Input);
        return result switch
        {
            SpotifyPlaylistLinkResult.Linked linked => Ok(new LinkedSpotifyPlaylistResponse
            {
                Message = linked.Message,
                PlaylistName = linked.PlaylistName,
                NewArtistCount = linked.NewArtistCount,
                TruncatedAtTrackCap = linked.TruncatedAtTrackCap
            }),
            SpotifyPlaylistLinkResult.NotReadable => NotFound(SpotifyPlaylistReadErrors.NotReadable),
            SpotifyPlaylistLinkResult.InvalidInput => BadRequest(SpotifyPlaylistReadErrors.InvalidInput),
            SpotifyPlaylistLinkResult.Duplicate => Conflict(SpotifyPlaylistLinkErrors.Duplicate),
            SpotifyPlaylistLinkResult.CapReached => Conflict(SpotifyPlaylistLinkErrors.CapReached),
        };
    }

    [Authorize]
    [HttpDelete("spotify/playlists/{spotifyId}")]
    public async Task<IActionResult> UnlinkPublicPlaylist([FromRoute] string spotifyId)
    {
        var userId = _authenticationService.GetUserId();
        var unlinked = await _spotifyPlaylistLinkService.UnlinkAsync(userId, spotifyId);
        return unlinked ? NoContent() : NotFound();
    }
}