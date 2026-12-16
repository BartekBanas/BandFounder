using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BandFounder.Domain.Entities;

[Table("Account")]
public class Account : Entity
{
    [Key] 
    public Guid Id { get; set; }
    
    [MinLength(3), MaxLength(32)]
    public required string Name { get; set; }

    public required string PasswordHash { get; set; }

    /// <summary>
    /// Incremented whenever the password changes. Embedded in JWTs so old tokens can be rejected.
    /// </summary>
    public int PasswordVersion { get; set; }

    [EmailAddress]
    public required string Email { get; set; }
    
    public int? AcceptedAgreementVersion { get; init; }

    public DateTime DateCreated { get; set; } = DateTime.UtcNow;

    public DateTime? EmailVerifiedAt { get; set; }

    public virtual AccountNotificationPreferences NotificationPreferences { get; set; } = new();
    
    public virtual SpotifyTokens? SpotifyTokens { get; set; }
    
    // Many-to-Many relationship with Artist
    public virtual List<Artist> Artists { get; set; } = [];
    
    // One-to-Many relationship with Listing
    public virtual List<Listing> Listings { get; set; } = [];
    
    // One-to-Many relationship with Listing
    public virtual List<MusicianSlot> AssignedMusicianSlots  { get; set; } = [];
    
    // Many-to-Many relationship with MusicRole
    public virtual List<MusicianRole> MusicianRoles { get; set; } = [];
    
    // Many-to-Many relationship with Chatroom
    public virtual List<Chatroom> Chatrooms { get; set; } = [];
    
    public virtual ProfilePicture? ProfilePicture { get; set; }
}