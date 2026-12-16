using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BandFounder.Domain.Entities;

public class SpotifyTokens : Entity
{
    [Key, ForeignKey("Account")]
    public required Guid AccountId { get; init; }
    
    public required string AccessToken { get; set; }
    
    public required string RefreshToken { get; set; }
    
    [ConcurrencyCheck]
    public required DateTime ExpirationDate { get; set; }
    
    public virtual Account Account { get; init; } = null!;
}