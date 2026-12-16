using System.Security.Cryptography;
using System.Text;
using BandFounder.Application.Services.Email;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BandFounder.Api;

public sealed record SpotifyCallback(string? State, string? Code);

public sealed class SpotifyAuthorization(IMemoryCache cache, IOptions<EmailOptions> options, IWebHostEnvironment env)
{
    private sealed class Attempt(string redirectUri)
    {
        private int _used;
        public string? Consume() => Interlocked.Exchange(ref _used, 1) == 0 ? redirectUri : null;
    }

    public string Begin(Guid user, string session, string clientId)
    {
        var origin = new Uri(options.Value.FrontendBaseUrl, UriKind.Absolute);
        var local = origin.IsLoopback && (env.IsDevelopment() || env.IsEnvironment("Testing"))
            && origin.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6;
        if ((origin.IsLoopback && !local) || (origin.Scheme != "https" && !(local && origin.Scheme == "http")))
        {
            throw new InvalidOperationException("Set FRONTEND_BASE_URL to the registered HTTPS frontend origin.");
        }

        var redirectUri = new Uri(origin, "/spotifyConnection/callback/").AbsoluteUri;
        var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        cache.Set(Key(user, session, state), new Attempt(redirectUri), TimeSpan.FromMinutes(10));
        return QueryHelpers.AddQueryString("https://accounts.spotify.com/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = clientId,
            ["response_type"] = "code",
            ["scope"] = "user-top-read user-follow-read",
            ["show_dialog"] = "true",
            ["redirect_uri"] = redirectUri,
            ["state"] = state
        });
    }

    public string? Consume(Guid user, string session, string? state)
    {
        if (string.IsNullOrWhiteSpace(state)) return null;
        var key = Key(user, session, state);
        if (!cache.TryGetValue<Attempt>(key, out var attempt)) return null;
        cache.Remove(key);
        return attempt?.Consume();
    }

    private static string Key(Guid user, string session, string state)
    {
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(session)));
        return $"spotify:{user}:{fingerprint}:{state}";
    }
}
