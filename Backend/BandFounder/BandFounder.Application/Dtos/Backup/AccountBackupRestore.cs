using BandFounder.Domain.Entities;

namespace BandFounder.Application.Dtos.Backup;

public static class AccountBackupRestore
{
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
