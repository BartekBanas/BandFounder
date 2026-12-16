using BandFounder.Application.Dtos.Listings;

namespace BandFounder.Application.Dtos.Backup;

public class AccountBackup
{
    public string Name { get; init; }
    public string Email { get; init; }
    public int? AcceptedAgreementVersion { get; init; }
    public DateTime? EmailVerifiedAt { get; init; }
    public bool EmailOnNewMessage { get; init; } = true;
    public int EmailUnreadDelayMinutes { get; init; } = 1440;
    public ProfilePictureBackup? ProfilePicture { get; set; }
    public List<string> MusicianRoles { get; set; }
    // Legacy 'artists' included listening history and must never be restored.
    public List<string> ManualArtists { get; set; } = [];
    public List<ListingCreateDto>? Listings { get; set; }
}