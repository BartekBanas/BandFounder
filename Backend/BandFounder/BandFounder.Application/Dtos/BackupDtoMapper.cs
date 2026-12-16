using BandFounder.Application.Dtos.Backup;
using BandFounder.Domain.Entities;

namespace BandFounder.Application.Dtos;

public static class BackupDtoMapper
{
    public static IEnumerable<AccountBackup> ToBackupDto(this IEnumerable<Account> accounts)
    {
        return accounts.Select<Account, AccountBackup>(account => account.ToBackupDto());
    }

    public static AccountBackup ToBackupDto(this Account account)
    {
        return new AccountBackup
        {
            Name = account.Name,
            Email = account.Email,
            AcceptedAgreementVersion = account.AcceptedAgreementVersion,
            EmailVerifiedAt = account.EmailVerifiedAt,
            EmailOnNewMessage = account.NotificationPreferences.EmailOnNewMessage,
            EmailUnreadDelayMinutes = account.NotificationPreferences.EmailUnreadDelayMinutes,
            ProfilePicture = account.ProfilePicture?.ToBackupDto(),
            MusicianRoles = account.MusicianRoles.Select(role => role.Name).ToList(),
            ManualArtists = account.Artists.Select(artist => artist.Name).ToList()
        };
    }
    
    public static ProfilePictureBackup ToBackupDto(this ProfilePicture? profilePicture)
    {
        return new ProfilePictureBackup
        {
            MimeType = profilePicture.MimeType,
            ImageDataBase64 = Convert.ToBase64String(profilePicture.ImageData)
        };
    }
}