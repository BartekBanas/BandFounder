using BandFounder.Application.Exceptions;
using BandFounder.Domain.Entities;

namespace BandFounder.Application.Dtos.Backup;

public static class AccountBackupRestore
{
    public static void ValidatePlaylists(AccountBackup backup, IReadOnlyList<AccountArtistBackup> artistLinks)
    {
        var playlistIds = new HashSet<string>();
        foreach (var playlist in backup.LinkedPlaylists ?? [])
        {
            if (playlist is null || string.IsNullOrWhiteSpace(playlist.SpotifyId) || !playlistIds.Add(playlist.SpotifyId))
            {
                throw new BadRequestException("Backup contains a missing or duplicate linked playlist ID.");
            }
        }

        foreach (var source in artistLinks.SelectMany(link => link.Sources))
        {
            var valid = source?.Kind switch
            {
                ArtistSourceKind.LinkedPlaylist =>
                    source.LinkedPlaylistId is { } id && playlistIds.Contains(id),
                ArtistSourceKind.Manual or ArtistSourceKind.SpotifySignIn => source.LinkedPlaylistId is null,
                _ => false
            };
            if (!valid)
            {
                throw new BadRequestException("Backup contains an invalid artist source.");
            }
        }
    }

    public static void ApplyMusicProfile(
        Account account,
        AccountBackup backup,
        IEnumerable<(AccountArtistBackup Link, Artist Artist)> artistLinks)
    {
        foreach (var playlist in backup.LinkedPlaylists ?? [])
        {
            account.LinkedPlaylists.Add(new LinkedPlaylist
            {
                AccountId = account.Id,
                SpotifyId = playlist.SpotifyId,
                Name = playlist.Name,
                LinkedAt = playlist.LinkedAt == default ? DateTime.UtcNow : playlist.LinkedAt
            });
        }

        foreach (var (link, artist) in artistLinks)
        {
            foreach (var source in link.Sources)
            {
                account.HoldArtist(artist, source.ToSource());
            }
        }
    }

    public static IEnumerable<AccountArtistBackup> ArtistLinksToRestore(AccountBackup backup)
    {
        if (backup.ArtistLinks is { Count: > 0 })
        {
            foreach (var link in backup.ArtistLinks)
            {
                if (link is null)
                {
                    throw new BadRequestException("Backup contains a missing artist link.");
                }

                yield return link.Sources is { Count: > 0 }
                    ? link
                    : new AccountArtistBackup
                    {
                        ArtistId = link.ArtistId,
                        Name = link.Name,
                        Sources = [new ArtistSourceBackup { Kind = ArtistSourceKind.Manual }]
                    };
            }

            yield break;
        }

        foreach (var name in backup.Artists ?? [])
        {
            yield return new AccountArtistBackup
            {
                Name = name,
                Sources = [new ArtistSourceBackup { Kind = ArtistSourceKind.Manual }]
            };
        }
    }
}
