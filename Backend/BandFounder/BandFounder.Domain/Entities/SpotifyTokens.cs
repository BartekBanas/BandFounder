using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BandFounder.Domain.Entities;

public class SpotifyTokens : Entity
{
    [Key, ForeignKey("Account")]
    public required Guid AccountId { get; init; }
    
    public Guid ConnectionGeneration { get; set; } = Guid.NewGuid();

    public required string AccessToken { get; set; }
    
    public required string RefreshToken { get; set; }
    
    public required DateTime ExpirationDate { get; set; }
    
    public virtual Account Account { get; init; } = null!;
}