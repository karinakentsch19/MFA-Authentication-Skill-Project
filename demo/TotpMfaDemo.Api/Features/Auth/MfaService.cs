using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace TotpMfaDemo.Api.Features.Auth;

public sealed class MfaService(IUserStore users, TotpService totp, IDataProtectionProvider protectionProvider)
{
    private readonly IDataProtector _protector = protectionProvider.CreateProtector("TotpMfaDemo.TotpSecret.v1");
    private readonly ConcurrentDictionary<string, Challenge> _challenges = new();

    public string? BeginSetup(Guid userId)
    {
        var user = users.FindById(userId);
        if (user is null) return null;
        lock (user.MfaLock)
        {
            var secret = totp.CreateSecret();
            user.PendingTotpSecret = _protector.Protect(secret);
            users.SaveChanges(user);
            return secret;
        }
    }

    public bool ConfirmSetup(Guid userId, string? code)
    {
        var user = users.FindById(userId);
        if (user is null) return false;
        lock (user.MfaLock)
        {
            if (user.PendingTotpSecret is null) return false;
            var secret = _protector.Unprotect(user.PendingTotpSecret);
            if (!totp.TryVerify(secret, code, out var step)) return false;
            var pendingSecret = user.PendingTotpSecret;
            var previousStep = user.LastTotpStep;
            user.TotpSecret = user.PendingTotpSecret;
            user.PendingTotpSecret = null;
            user.LastTotpStep = step;
            try { users.SaveChanges(user); }
            catch
            {
                user.TotpSecret = null;
                user.PendingTotpSecret = pendingSecret;
                user.LastTotpStep = previousStep;
                throw;
            }
            return true;
        }
    }

    public bool Disable(Guid userId, string? code)
    {
        var user = users.FindById(userId);
        if (user is null) return false;
        lock (user.MfaLock)
        {
            if (user.TotpSecret is null || !totp.TryVerify(_protector.Unprotect(user.TotpSecret), code, out var step) || step <= user.LastTotpStep) return false;
            var previousSecret = user.TotpSecret;
            var previousStep = user.LastTotpStep;
            user.TotpSecret = null;
            user.PendingTotpSecret = null;
            user.LastTotpStep = -1;
            try { users.SaveChanges(user); }
            catch
            {
                user.TotpSecret = previousSecret;
                user.LastTotpStep = previousStep;
                throw;
            }
            return true;
        }
    }

    public bool IsEnabled(DemoUser user) { lock (user.MfaLock) return user.TotpSecret is not null; }

    public string CreateChallenge(DemoUser user)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        _challenges[token] = new Challenge(user.Id, DateTimeOffset.UtcNow.AddMinutes(5));
        return token;
    }

    public bool CompleteChallenge(string? token, string? code, out DemoUser? user)
    {
        user = null;
        if (string.IsNullOrWhiteSpace(token) || !_challenges.TryGetValue(token, out var challenge)) return false;
        if (challenge.ExpiresAt <= DateTimeOffset.UtcNow || challenge.Attempts >= 5)
        {
            _challenges.TryRemove(token, out _);
            return false;
        }
        var found = users.FindById(challenge.UserId);
        if (found is null) { _challenges.TryRemove(token, out _); return false; }
        lock (found.MfaLock)
        {
            if (!_challenges.ContainsKey(token)) return false;
            if (found.TotpSecret is null || !totp.TryVerify(_protector.Unprotect(found.TotpSecret), code, out var step) || step <= found.LastTotpStep)
            {
                challenge.Attempts++;
                if (challenge.Attempts >= 5) _challenges.TryRemove(token, out _);
                return false;
            }
            var previousStep = found.LastTotpStep;
            found.LastTotpStep = step;
            try { users.SaveChanges(found); }
            catch
            {
                found.LastTotpStep = previousStep;
                throw;
            }
            if (!_challenges.TryRemove(token, out _)) return false;
            user = found;
            return true;
        }
    }

    private sealed class Challenge(Guid userId, DateTimeOffset expiresAt)
    {
        public Guid UserId { get; } = userId;
        public DateTimeOffset ExpiresAt { get; } = expiresAt;
        public int Attempts { get; set; }
    }
}
