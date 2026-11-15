using System.ComponentModel.DataAnnotations;

namespace TotpMfaDemo.Api.Features.Auth;

public sealed class RegisterRequest
{
    [Required, EmailAddress, MaxLength(254)]
    public string Email { get; init; } = string.Empty;

    [Required, MinLength(12), MaxLength(128)]
    public string Password { get; init; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required, EmailAddress, MaxLength(254)]
    public string Email { get; init; } = string.Empty;

    [Required, MaxLength(128)]
    public string Password { get; init; } = string.Empty;
}

public sealed class TotpCodeRequest
{
    [Required, RegularExpression("^[0-9]{6}$")]
    public string Code { get; init; } = string.Empty;
}

public sealed class MfaChallengeRequest
{
    [Required, MaxLength(128)]
    public string ChallengeToken { get; init; } = string.Empty;
    [Required, RegularExpression("^[0-9]{6}$")]
    public string Code { get; init; } = string.Empty;
}

public sealed record UserResponse(Guid Id, string Email);

public sealed record LoginResponse(string Message, UserResponse? User = null, bool RequiresMfa = false, string? ChallengeToken = null, DateTimeOffset? ChallengeExpiresAt = null, bool RequiresMfaSetup = false);
public sealed record TotpSetupResponse(string Message, string QrCodeDataUrl);

public sealed record RegisterResponse(string Message, UserResponse User);
