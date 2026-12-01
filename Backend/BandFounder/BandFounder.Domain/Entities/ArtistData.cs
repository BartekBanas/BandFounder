namespace BandFounder.Domain.Entities;

/// <summary>Incoming artist details (from Spotify or a backup) to match against or add to the artist catalog.</summary>
public sealed record ArtistData(string? Id, string Name)
{
    private const string SpotifyUriPrefix = "spotify:artist:";

    public IReadOnlyList<string> Genres { get; init; } = [];

    public int Popularity { get; init; }

    public static ArtistData FromSpotify(string id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var artistId = id.StartsWith(SpotifyUriPrefix, StringComparison.OrdinalIgnoreCase)
            ? id[SpotifyUriPrefix.Length..]
            : id;
        ArgumentException.ThrowIfNullOrWhiteSpace(artistId);
        return new ArtistData(artistId, name);
    }
}
