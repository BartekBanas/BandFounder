using System.Linq.Expressions;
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
    private IRepository<Artist> _artistRepository;
    private IRepository<Account> _accountRepository;
    private IRepository<Genre> _genreRepository;
    private IMusicProfileProvider _musicProfileProvider;
    private IUnitOfWork _unitOfWork;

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
        _artistRepository = Substitute.For<IRepository<Artist>>();
        _accountRepository = Substitute.For<IRepository<Account>>();
        _genreRepository = Substitute.For<IRepository<Genre>>();
        _musicProfileProvider = Substitute.For<IMusicProfileProvider>();
        _musicProfileProvider
            .InvalidateForArtistsAsync(Arg.Any<IReadOnlyCollection<string>>())
            .Returns(Task.CompletedTask);
        _unitOfWork = Substitute.For<IUnitOfWork>();
        _unitOfWork.ExecuteForAccountAsync(Arg.Any<Guid>(), Arg.Any<Func<Task>>())
            .Returns(callInfo => callInfo.Arg<Func<Task>>()());
        _artistRepository.GetAsync(
                Arg.Any<Expression<Func<Artist, bool>>>(),
                Arg.Any<Func<IQueryable<Artist>, IOrderedQueryable<Artist>>>(),
                Arg.Any<string[]>())
            .Returns(Array.Empty<Artist>());
        _genreRepository.GetAsync(
                Arg.Any<Expression<Func<Genre, bool>>>(),
                Arg.Any<Func<IQueryable<Genre>, IOrderedQueryable<Genre>>>(),
                Arg.Any<string[]>())
            .Returns(Array.Empty<Genre>());
        _artistRepository.CreateAsync(Arg.Any<Artist>()).Returns(call => call.Arg<Artist>());
        _genreRepository.CreateAsync(Arg.Any<Genre>()).Returns(call => call.Arg<Genre>());

        _spotifyConnectionService = new SpotifyConnectionService(
            _spotifyClient,
            _spotifyTokensRepository,
            _artistRepository,
            _accountRepository,
            _genreRepository,
            _spotifyAppCredentialsService,
            _musicProfileProvider,
            _unitOfWork);
    }

    [Test]
    public async Task SaveRelevantArtists_Should_Save_Artists_When_Not_Already_Exists()
    {
        // Arrange
        var userId = new Guid();
        const string testToken = "testToken";
        var topArtists = new List<SpotifyArtistDto>
        {
            new() { Id = "artist1", Name = "Artist 1", Popularity = 90, Genres = ["rock"] },
        };
        var followedArtists = new List<SpotifyArtistDto>
        {
            new() { Id = "artist2", Name = "Artist 2", Popularity = 80, Genres = ["pop"] },
        };

        var account = new Account
        {
            Id = userId, Artists = [], Email = "test@mail", Name = "test", DateCreated = DateTime.Now,
            PasswordHash = "pass"
        };

        // Mock dependencies
        _accountRepository.GetOneRequiredAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string[]>()).Returns(account);
        StubConnection(new SpotifyTokens
        {
            AccountId = userId,
            AccessToken = testToken,
            RefreshToken = "",
            ExpirationDate = DateTime.Now.AddHours(1),
        });

        account.SpotifyTokens = await _spotifyTokensRepository.GetOneAsync(userId);
        _spotifyClient.GetTopArtistsAsync(testToken, Arg.Any<int>(), Arg.Any<string>()).Returns(Task.FromResult(topArtists));
        _spotifyClient.GetFollowedArtistsAsync(testToken).Returns(Task.FromResult(followedArtists));

        // Act
        var savedArtists = await _spotifyConnectionService.SaveRelevantArtists(userId);

        // Assert
        Assert.That(savedArtists, Has.Count.EqualTo(2));
        Assert.That(account.ArtistLinks, Has.Count.EqualTo(2));
        Assert.That(
            account.ArtistLinks.SelectMany(link => link.Sources).Select(source => source.ToSource()).Distinct(),
            Is.EquivalentTo(new[] { ArtistSource.SpotifySignIn() }));
        await _artistRepository.Received(2).CreateAsync(Arg.Any<Artist>()); // Ensure two artists are created
        await _genreRepository.Received(2).CreateAsync(Arg.Any<Genre>()); // Ensure two genres are created
        await _accountRepository.Received(1).SaveChangesAsync(); // Ensure changes are saved
        _musicProfileProvider.Received(1).Invalidate(userId);
    }

    [Test]
    public async Task SaveRelevantArtists_ShouldInvalidateProfilesForEnrichedSharedArtist()
    {
        var userId = Guid.NewGuid();
        var sharedArtist = new Artist
        {
            Id = "artist-1",
            Name = "Artist 1",
            Genres = []
        };
        var account = new Account
        {
            Id = userId,
            Artists = [sharedArtist],
            Email = "test@mail",
            Name = "test",
            DateCreated = DateTime.UtcNow,
            PasswordHash = "pass"
        };

        _accountRepository.GetOneRequiredAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string[]>()).Returns(account);
        _artistRepository.GetAsync(
                Arg.Any<Expression<Func<Artist, bool>>>(),
                Arg.Any<Func<IQueryable<Artist>, IOrderedQueryable<Artist>>>(),
                Arg.Any<string[]>())
            .Returns(new[] { sharedArtist });
        StubConnection(new SpotifyTokens
        {
            AccountId = userId,
            AccessToken = "token",
            RefreshToken = "",
            ExpirationDate = DateTime.UtcNow.AddHours(1)
        });
        account.SpotifyTokens = await _spotifyTokensRepository.GetOneAsync(userId);
        _spotifyClient.GetTopArtistsAsync("token", Arg.Any<int>(), Arg.Any<string>())
            .Returns([new SpotifyArtistDto
            {
                Id = "artist-1",
                Name = "Artist 1",
                Genres = ["Rock"]
            }]);
        _spotifyClient.GetFollowedArtistsAsync("token").Returns([]);

        await _spotifyConnectionService.SaveRelevantArtists(userId);

        await _musicProfileProvider.Received(1)
            .InvalidateForArtistsAsync(Arg.Is<IReadOnlyCollection<string>>(ids =>
                ids.SequenceEqual(new[] { "artist-1" })));
    }

    [Test]
    public async Task SaveRelevantArtists_ShouldNotInvalidateWhenTransactionFails()
    {
        var userId = Guid.NewGuid();
        StubConnection(new SpotifyTokens
        {
            AccountId = userId,
            AccessToken = "token",
            RefreshToken = "",
            ExpirationDate = DateTime.UtcNow.AddHours(1)
        });
        _spotifyClient.GetTopArtistsAsync("token", Arg.Any<int>(), Arg.Any<string>())
            .Returns([new SpotifyArtistDto { Id = "artist-1", Name = "Artist 1", Genres = ["Rock"] }]);
        _spotifyClient.GetFollowedArtistsAsync("token").Returns([]);
        _unitOfWork.ExecuteForAccountAsync(Arg.Any<Guid>(), Arg.Any<Func<Task>>())
            .Returns<Task>(_ => throw new InvalidOperationException("boom"));

        Assert.ThrowsAsync<InvalidOperationException>(() =>
            _spotifyConnectionService.SaveRelevantArtists(userId));

        _musicProfileProvider.DidNotReceive().Invalidate(Arg.Any<Guid>());
        await _musicProfileProvider.DidNotReceive()
            .InvalidateForArtistsAsync(Arg.Any<IReadOnlyCollection<string>>());
    }

    [Test]
    public async Task SaveRelevantArtists_Should_Not_Add_Existing_Artists()
    {
        // Arrange
        var userId = new Guid();
        const string testToken = "testToken";
        var existingArtist = new Artist
        {
            Id = "artist1",
            Name = "Artist 1",
            Genres = [new Genre
                {
                    Name = "Pop"
                }
            ]
        };
        var topArtists = new List<SpotifyArtistDto>
        {
            new() { Id = "artist1", Name = "Artist 1", Popularity = 90, Genres = ["rock"] }
        };
        var followedArtists = new List<SpotifyArtistDto>
        {
            new() { Id = "artist2", Name = "Artist 2", Popularity = 80, Genres = ["pop"] }
        };

        var account = new Account
        {
            Id = userId, Email = "test@mail", Name = "test", DateCreated = DateTime.Now,
            PasswordHash = "pass"
        };
        account.HoldArtist(existingArtist, ArtistSource.SpotifySignIn());

        // Mock dependencies
        _accountRepository.GetOneRequiredAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string[]>()).Returns(account);
        _artistRepository.GetAsync(
                Arg.Any<Expression<Func<Artist, bool>>>(),
                Arg.Any<Func<IQueryable<Artist>, IOrderedQueryable<Artist>>>(),
                Arg.Any<string[]>())
            .Returns(call =>
            {
                var filter = call.Arg<Expression<Func<Artist, bool>>>().Compile();
                return filter(existingArtist) ? new[] { existingArtist } : Array.Empty<Artist>();
            });
        StubConnection(new SpotifyTokens
        {
            AccountId = userId,
            AccessToken = testToken,
            RefreshToken = "",
            ExpirationDate = DateTime.Now.AddHours(1),
        });

        account.SpotifyTokens = await _spotifyTokensRepository.GetOneAsync(userId);
        _spotifyClient.GetTopArtistsAsync(testToken, Arg.Any<int>(), Arg.Any<string>()).Returns(Task.FromResult(topArtists));
        _spotifyClient.GetFollowedArtistsAsync(testToken).Returns(Task.FromResult(followedArtists));

        // Act
        var savedArtists = await _spotifyConnectionService.SaveRelevantArtists(userId);

        // Assert
        Assert.That(savedArtists, Has.Count.EqualTo(1)); // Only the newly held artist is returned
        await _artistRepository.Received(1).CreateAsync(Arg.Any<Artist>()); // Only the missing artist should be created
        await _accountRepository.Received(1).SaveChangesAsync(); // Ensure changes are saved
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

        StubConnection(expiredTokens);
        _spotifyClient.RefreshTokenAsync(Arg.Any<string>(), Arg.Any<SpotifyAppCredentials>())
            .Returns<Task<SpotifyTokensResponse>>(_ => throw new SpotifyRefreshTokenExpiredException());

        var ex = Assert.ThrowsAsync<SpotifyReauthorizationRequiredException>(
            () => _spotifyConnectionService.GetTopArtistsAsync(userId));

        Assert.That(ex!.Message, Does.Contain("expired"));
        await _spotifyTokensRepository.Received(1).DeleteOneAsync(userId);
        await _spotifyTokensRepository.Received(1).SaveChangesAsync();
        await _spotifyClient.DidNotReceive().GetTopArtistsAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string>());
    }

    [TestCase("")]
    [TestCase("rotated-refresh")]
    public async Task GetAccessTokenAsync_SavesRefreshWithoutChangingConnectionGeneration(string refreshToken)
    {
        var tokens = NewExpiredConnection();
        var originalRefreshToken = tokens.RefreshToken;
        var generation = tokens.ConnectionGeneration;
        StubConnection(tokens);
        _spotifyClient.RefreshTokenAsync(originalRefreshToken, Arg.Any<SpotifyAppCredentials>())
            .Returns(new SpotifyTokensResponse { AccessToken = "new-access", RefreshToken = refreshToken, ExpiresIn = 3600 });

        var accessToken = await _spotifyConnectionService.GetAccessTokenAsync(tokens.AccountId);

        Assert.That(accessToken, Is.EqualTo("new-access"));
        Assert.That(tokens.AccessToken, Is.EqualTo("new-access"));
        Assert.That(tokens.RefreshToken, Is.EqualTo(refreshToken.Length == 0 ? originalRefreshToken : refreshToken));
        Assert.That(tokens.ConnectionGeneration, Is.EqualTo(generation));
        Assert.That(tokens.ExpirationDate, Is.GreaterThan(DateTime.UtcNow));
        await _spotifyTokensRepository.Received(1).SaveChangesAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GetAccessTokenAsync_DiscardsRefreshAfterReconnect(bool refreshFails)
    {
        var oldConnection = NewExpiredConnection();
        StubConnection(oldConnection);
        var response = DelayRefresh(oldConnection.RefreshToken);
        var refresh = _spotifyConnectionService.GetAccessTokenAsync(oldConnection.AccountId);
        var replacement = new SpotifyTokens
        {
            AccountId = oldConnection.AccountId,
            AccessToken = oldConnection.AccessToken,
            RefreshToken = oldConnection.RefreshToken,
            ExpirationDate = oldConnection.ExpirationDate
        };
        _spotifyTokensRepository.GetOneAsync(oldConnection.AccountId).Returns(replacement);
        FinishRefresh(response, refreshFails);

        Assert.ThrowsAsync<SpotifyAccountNotLinkedException>(async () => await refresh);

        Assert.That(replacement.AccessToken, Is.EqualTo(oldConnection.AccessToken));
        Assert.That(replacement.RefreshToken, Is.EqualTo(oldConnection.RefreshToken));
        await _spotifyTokensRepository.DidNotReceive().DeleteOneAsync(oldConnection.AccountId);
        await _spotifyTokensRepository.DidNotReceive().SaveChangesAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GetAccessTokenAsync_UsesTokensSavedByCompetingRefresh(bool refreshFails)
    {
        var snapshot = NewExpiredConnection();
        StubConnection(snapshot);
        var response = DelayRefresh(snapshot.RefreshToken);
        var refresh = _spotifyConnectionService.GetAccessTokenAsync(snapshot.AccountId);
        var savedTokens = new SpotifyTokens
        {
            AccountId = snapshot.AccountId,
            ConnectionGeneration = snapshot.ConnectionGeneration,
            AccessToken = "winner-access",
            RefreshToken = snapshot.RefreshToken,
            ExpirationDate = DateTime.UtcNow.AddHours(1)
        };
        _spotifyTokensRepository.GetOneAsync(snapshot.AccountId).Returns(savedTokens);
        FinishRefresh(response, refreshFails);

        Assert.That(await refresh, Is.EqualTo("winner-access"));
        Assert.That(savedTokens.RefreshToken, Is.EqualTo(snapshot.RefreshToken));
        await _spotifyTokensRepository.DidNotReceive().DeleteOneAsync(snapshot.AccountId);
        await _spotifyTokensRepository.DidNotReceive().SaveChangesAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SaveRelevantArtists_RejectsResultsWhenConnectionChangesDuringSpotifyFetch(bool reconnect)
    {
        var liveConnection = new SpotifyTokens
        {
            AccountId = Guid.NewGuid(),
            AccessToken = "old-access",
            RefreshToken = "old-refresh",
            ExpirationDate = DateTime.UtcNow.AddHours(1)
        };
        var account = new Account
        {
            Id = liveConnection.AccountId,
            Name = "listener",
            Email = "listener@example.com",
            PasswordHash = "test-hash",
            SpotifyTokens = liveConnection
        };
        StubConnection(liveConnection);
        _accountRepository.GetOneRequiredAsync(account.Id, nameof(Account.Id), Arg.Any<string[]>()).Returns(account);
        var topArtists = new TaskCompletionSource<List<SpotifyArtistDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _spotifyClient.GetTopArtistsAsync(liveConnection.AccessToken, Arg.Any<int>(), Arg.Any<string>())
            .Returns(topArtists.Task);
        _spotifyClient.GetFollowedArtistsAsync(liveConnection.AccessToken).Returns([]);
        var sync = _spotifyConnectionService.SaveRelevantArtists(account.Id);
        account.SpotifyTokens = reconnect
            ? new SpotifyTokens
            {
                AccountId = account.Id,
                AccessToken = "new-access",
                RefreshToken = "new-refresh",
                ExpirationDate = DateTime.UtcNow.AddHours(1)
            }
            : null;
        topArtists.SetResult([new SpotifyArtistDto { Id = "old-artist", Name = "Old artist", Genres = ["rock"] }]);

        Assert.ThrowsAsync<SpotifyAccountNotLinkedException>(async () => await sync);

        Assert.That(account.ArtistLinks, Is.Empty);
        await _artistRepository.DidNotReceive().CreateAsync(Arg.Any<Artist>());
        await _accountRepository.DidNotReceive().SaveChangesAsync();
        _musicProfileProvider.DidNotReceive().Invalidate(account.Id);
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
        var previousGeneration = existingTokens.ConnectionGeneration;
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

        account.SpotifyTokens = existingTokens;
        _accountRepository.GetOneRequiredAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string[]>()).Returns(account);
        _spotifyClient.RequestAccessTokenAsync(connectionDto, Arg.Any<SpotifyAppCredentials>())
            .Returns(tokenResponse);
        _spotifyClient.GetTopArtistsAsync("new-access", Arg.Any<int>(), Arg.Any<string>()).Returns([]);
        _spotifyClient.GetFollowedArtistsAsync("new-access").Returns([]);

        await _spotifyConnectionService.LinkAccountToSpotify(connectionDto, userId);

        Assert.That(existingTokens.AccessToken, Is.EqualTo("new-access"));
        Assert.That(existingTokens.RefreshToken, Is.EqualTo("new-refresh"));
        Assert.That(existingTokens.ConnectionGeneration, Is.Not.EqualTo(previousGeneration));
        await _spotifyTokensRepository.DidNotReceive().CreateAsync(Arg.Any<SpotifyTokens>());
        await _accountRepository.Received(1).SaveChangesAsync();
    }

    [Test]
    public async Task LinkAccountToSpotify_DoesNotStartWritingUntilArtistFetchSucceeds()
    {
        var accountId = Guid.NewGuid();
        var connectionDto = new SpotifyConnectionDto
        {
            AuthorizationCode = "auth-code",
            BaseFrontendAppUrl = "http://localhost/callback"
        };
        _spotifyClient.RequestAccessTokenAsync(connectionDto, Arg.Any<SpotifyAppCredentials>())
            .Returns(new SpotifyTokensResponse { AccessToken = "access", RefreshToken = "refresh", ExpiresIn = 3600 });
        _spotifyClient.GetTopArtistsAsync("access", Arg.Any<int>(), Arg.Any<string>()).Returns([]);
        _spotifyClient.GetFollowedArtistsAsync("access")
            .Returns(Task.FromException<List<SpotifyArtistDto>>(new HttpRequestException("Spotify unavailable")));

        Assert.ThrowsAsync<HttpRequestException>(() =>
            _spotifyConnectionService.LinkAccountToSpotify(connectionDto, accountId));

        await _unitOfWork.DidNotReceive().ExecuteForAccountAsync(accountId, Arg.Any<Func<Task>>());
        await _spotifyTokensRepository.DidNotReceive().CreateAsync(Arg.Any<SpotifyTokens>());
        await _accountRepository.DidNotReceive().SaveChangesAsync();
    }

    private static SpotifyTokens NewExpiredConnection() => new()
    {
        AccountId = Guid.NewGuid(),
        AccessToken = "old-access",
        RefreshToken = "old-refresh",
        ExpirationDate = DateTime.UtcNow.AddHours(-1)
    };

    private TaskCompletionSource<SpotifyTokensResponse> DelayRefresh(string refreshToken)
    {
        var response = new TaskCompletionSource<SpotifyTokensResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _spotifyClient.RefreshTokenAsync(refreshToken, Arg.Any<SpotifyAppCredentials>()).Returns(response.Task);
        return response;
    }

    private static void FinishRefresh(TaskCompletionSource<SpotifyTokensResponse> response, bool refreshFails)
    {
        if (refreshFails)
        {
            response.SetException(new SpotifyRefreshTokenExpiredException());
        }
        else
        {
            response.SetResult(new SpotifyTokensResponse
            {
                AccessToken = "late-access",
                RefreshToken = "late-refresh",
                ExpiresIn = 3600
            });
        }
    }

    private void StubConnection(SpotifyTokens tokens)
    {
        _spotifyTokensRepository.GetOneAsync(tokens.AccountId).Returns(tokens);
        _spotifyTokensRepository.QueryAsync(Arg.Any<Func<IQueryable<SpotifyTokens>, IQueryable<SpotifyTokens>>>())
            .Returns(call => call.Arg<Func<IQueryable<SpotifyTokens>, IQueryable<SpotifyTokens>>>()(
                new[] { tokens }.AsQueryable()).ToList());
    }
}
