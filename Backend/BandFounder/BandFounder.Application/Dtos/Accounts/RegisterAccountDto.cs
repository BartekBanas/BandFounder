namespace BandFounder.Application.Dtos.Accounts;

public class RegisterAccountDto
{
    public const int CurrentAgreementVersion = 1;
    public int? AcceptedAgreementVersion { get; init; }

    public required string Name { get; init; }

    public required string Email { get; init; }

    public required string Password { get; init; }
}