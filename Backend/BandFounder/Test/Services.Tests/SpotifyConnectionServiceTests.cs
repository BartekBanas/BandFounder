using BandFounder.Application.Services;
using BandFounder.Domain.Entities;
using BandFounder.Domain.Repositories;
using BandFounder.Infrastructure.Spotify.Dto;
using BandFounder.Infrastructure.Spotify.Exceptions;
using BandFounder.Infrastructure.Spotify.Services;
using NSubstitute;

namespace Services.Tests;

[TestFixture]
public class SpotifyConnectionServiceTests
{
    private SpotifyConnectionService _spotifyConnectionService;
    
    private ISpotifyClient _spotifyClient;
    private ISpotifyAppCredentialsService _spotifyAppCredentialsService;
    private IRepository<SpotifyTokens> _spotifyTokensRepository;
    private IRepository<Account> _accountRepository;

    [SetUp]
    public void Setup()
    {
        _spotifyClient = Substitute.For<ISpotifyClient>();
        _spotifyAppCredentialsService = Substitute.For<ISpotifyAppCredentialsService>();
        _spotifyAppCredentialsService.LoadCredentials().Returns(new SpotifyAppCredentials
        {
            ClientId = "test-client-id",
            ClientSecret = "test-client-secret"
        });
        _spotifyTokensRepository = Substitute.For<IRepository<SpotifyTokens>>();
        _accountRepository = Substitute.For<IRepository<Account>>();
        _spotifyConnectionService = new SpotifyConnectionService(
            _spotifyClient, _spotifyTokensRepository, _accountRepository, _spotifyAppCredentialsService);
    }

    [Test]
    public async Task GetTopArtistsAsync_Should_DeleteTokensAndThrow_WhenRefreshTokenExpired()
    {
        var userId = Guid.NewGuid();
        var expiredTokens = new SpotifyTokens
        {
            AccountId = userId,
            AccessToken = "old-access",
            RefreshToken = "expired-refresh",
            ExpirationDate = DateTime.UtcNow.AddHours(-1),
        };

        _spotifyTokensRepository.GetOneAsync(userId)!.Returns(Task.FromResult(expiredTokens));
        _spotifyClient.RefreshTokenAsync(Arg.Any<string>(), Arg.Any<SpotifyAppCredentials>())
            .Returns<Task<SpotifyTokensResponse>>(_ => throw new SpotifyRefreshTokenExpiredException());

        var ex = Assert.ThrowsAsync<SpotifyReauthorizationRequiredException>(
            () => _spotifyConnectionService.GetTopArtistsAsync(userId));

        Assert.That(ex!.Message, Does.Contain("expired"));
        await _spotifyTokensRepository.Received(1).DeleteOneAsync(userId);
        await _spotifyTokensRepository.Received(1).SaveChangesAsync();
        await _spotifyClient.DidNotReceive().GetTopArtistsAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>());
    }

    [Test]
    public void OutagePreservesConnection()
    {
        var id = Guid.NewGuid();
        _spotifyTokensRepository.GetOneAsync(id).Returns(new SpotifyTokens
        {
            AccountId = id, AccessToken = "old", RefreshToken = "refresh", ExpirationDate = DateTime.UtcNow.AddHours(-1)
        });
        _spotifyClient.RefreshTokenAsync("refresh", Arg.Any<SpotifyAppCredentials>())
            .Returns<Task<SpotifyTokensResponse>>(_ => throw new HttpRequestException());

        Assert.ThrowsAsync<HttpRequestException>(() => _spotifyConnectionService.GetAccessTokenAsync(id));
        _spotifyTokensRepository.DidNotReceive().DeleteOneAsync(id);
    }

    [Test]
    public async Task LinkAccountToSpotify_Should_UpdateExistingTokens_WhenAlreadyConnected()
    {
        var userId = Guid.NewGuid();
        var account = new Account
        {
            Id = userId,
            Artists = [],
            Email = "test@mail",
            Name = "test",
            DateCreated = DateTime.Now,
            PasswordHash = "pass"
        };
        var existingTokens = new SpotifyTokens
        {
            AccountId = userId,
            AccessToken = "old-access",
            RefreshToken = "old-refresh",
            ExpirationDate = DateTime.UtcNow.AddHours(-1),
        };
        var connectionDto = new SpotifyConnectionDto
        {
            AuthorizationCode = "auth-code",
            BaseFrontendAppUrl = "http://localhost/callback"
        };
        var tokenResponse = new SpotifyTokensResponse
        {
            AccessToken = "new-access",
            RefreshToken = "new-refresh",
            ExpiresIn = 3600
        };

        _accountRepository.GetOneRequiredAsync(userId).Returns(account);
        _spotifyTokensRepository.GetOneAsync(userId)!.Returns(Task.FromResult(existingTokens));
        _spotifyClient.RequestAccessTokenAsync(connectionDto, Arg.Any<SpotifyAppCredentials>())
            .Returns(tokenResponse);
        await _spotifyConnectionService.LinkAccountToSpotify(connectionDto, userId);

        await _spotifyClient.DidNotReceiveWithAnyArgs().GetTopArtistsAsync(default!, default, default!);
        await _spotifyClient.DidNotReceiveWithAnyArgs().GetFollowedArtistsAsync(default!);
        Assert.That(existingTokens.AccessToken, Is.EqualTo("new-access"));
        Assert.That(existingTokens.RefreshToken, Is.EqualTo("new-refresh"));
        await _spotifyTokensRepository.DidNotReceive().CreateAsync(Arg.Any<SpotifyTokens>());
        await _spotifyTokensRepository.Received().SaveChangesAsync();
    }
}
