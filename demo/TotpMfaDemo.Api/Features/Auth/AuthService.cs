using Microsoft.AspNetCore.Identity;

namespace TotpMfaDemo.Api.Features.Auth;

public sealed class AuthService(IUserStore userStore, IPasswordHasher<DemoUser> passwordHasher) : IAuthService
{
    public (DemoUser? User, bool EmailAlreadyExists) Register(string email, string password)
    {
        var user = new DemoUser
        {
            Email = NormalizeEmail(email),
            PasswordHash = string.Empty
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);

        return userStore.TryAdd(user)
            ? (user, false)
            : (null, true);
    }

    public DemoUser? ValidateCredentials(string email, string password)
    {
        var user = userStore.FindByEmail(NormalizeEmail(email));
        if (user is null)
        {
            return null;
        }

        var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded
            ? user
            : null;
    }

    public DemoUser? FindById(Guid id) => userStore.FindById(id);

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
