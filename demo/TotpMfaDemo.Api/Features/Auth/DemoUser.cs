namespace TotpMfaDemo.Api.Features.Auth;

public sealed class DemoUser
{
    internal object MfaLock { get; } = new();
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Email { get; init; }
    public required string PasswordHash { get; set; }
    internal string? PendingTotpSecret { get; set; }
    internal string? TotpSecret { get; set; }
    internal long LastTotpStep { get; set; } = -1;
}
