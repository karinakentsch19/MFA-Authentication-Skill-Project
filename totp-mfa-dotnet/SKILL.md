---
name: totp-mfa-dotnet
description: Implement TOTP multi-factor authentication in an existing ASP.NET Core REST API. Use when adding authenticator-app enrollment, QR setup, MFA verification during login, persistence, or security hardening to a .NET API.
---

# Add TOTP MFA to an existing .NET REST API

Use this tutorial when an ASP.NET Core API already has user accounts and password authentication, and needs an authenticator-app second factor. The example is based on the public [.NET 8 TotpCleanArch repository](https://github.com/mak-thevar/TotpCleanArch) and its [companion article](https://blog.mak-thevar.dev/mfa-dotnet-aspire-7c902ae0aa90). The repository demonstrates Otp.NET, EF Core with PostgreSQL, QR code support, and Clean Architecture. Adapt its ideas to the host API's existing identity, persistence, and token flow instead of copying its whole template.

## What the completed flow should do

TOTP (Time-based One-Time Password) derives a short numeric code from a shared secret and the current time. The API and an authenticator app independently calculate the code; they do not need to contact each other when the code is generated. The shared secret is the sensitive credential. Treat it like a password or signing key.

Implement two separate flows:

1. **Enrollment:** an authenticated user asks to set up MFA; the server creates a secret and an `otpauth://` provisioning URI (usually shown as a QR code); the user enters a code from the authenticator; only after successful verification does the server mark MFA enabled.
2. **Login:** after the password is verified, users without MFA receive the normal authenticated session. Users with MFA receive only a short-lived, narrowly scoped MFA challenge. A valid TOTP completes that challenge and then issues the normal access/refresh tokens.

Do not issue the ordinary bearer token after password-only authentication when MFA is enabled. Otherwise the second factor is optional in practice.

Protect the authorization boundary as well as the login flow: ordinary protected endpoints must require an MFA-verified principal/session, not merely an authenticated one. If users may enroll before enabling MFA, issue a separate short-lived setup-only session and authorize only setup/confirmation routes with it. On successful confirmation, replace it with the normal MFA-verified session. Do not let the setup-only session call profile, business, or other protected endpoints. If MFA is disabled, revoke or downgrade the current authenticated session so the next sign-in cannot silently regain single-factor access.

## 1. Fit the feature to the existing architecture

First inspect the API's registration/login handlers, user entity, EF Core mappings and migrations, authentication middleware, token issuer, and error conventions. Keep the current password hashing and identity model. Add MFA through the same seams the project already uses.

The reference repository separates responsibilities into Domain, Application, Infrastructure, and WebAPI. Its README identifies `User` and `TotpSettings` domain entities; `ITotpService` and use cases in Application; `TotpService`, `QrCodeService`, and EF Core in Infrastructure; and `AuthController`/`TotpController` in WebAPI. In an existing API, this often translates to:

| Responsibility | Typical location |
| --- | --- |
| `TotpSettings` (user ID, encrypted secret, enabled state, timestamps) | Domain/entity and database mapping |
| Enrollment, confirmation, disable, and login challenge use cases | Application/service layer |
| Otp.NET, QR image generation, secret protection, EF persistence | Infrastructure |
| `IQrCodeService` interface and provisioning flow | Application/service contract |
| Authenticated setup and login endpoints | Controllers or minimal API routes |

Keep the TOTP library behind an interface (for example, `ITotpService`) so the application layer does not depend on Otp.NET. Avoid storing the secret in a public user DTO or returning it from general profile endpoints.

## 2. Add TOTP generation and verification

Install Otp.NET in the infrastructure project, not every project in the solution:

```sh
dotnet add src/YourApi.Infrastructure package Otp.NET
```

The reference article uses a cryptographically random 20-byte secret, encoded as Base32 for provisioning, then verifies codes with Otp.NET and a small clock-drift window. A minimal service can follow this shape (adapt namespaces and package API version to the solution):

```csharp
using OtpNet;

public sealed class TotpService : ITotpService
{
    public string CreateSecret() =>
        Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(20));

    public bool Verify(string base32Secret, string code) =>
        new Totp(Base32Encoding.ToBytes(base32Secret)).VerifyTotp(
            code,
            out _,
            new VerificationWindow(previous: 1, future: 1));
}
```

Validate the submitted code as the expected number of digits before verification. A one-step window on either side is a usability/security tradeoff; keep it small, document it, and ensure server clocks are synchronized. The value of a successful time step can be returned from verification so the application can reject reuse of the same step. Add per-account and per-IP throttling and lockout/backoff for repeated failures.

## 3. Persist enrollment safely

Add an MFA record related to the existing user, or add equivalent fields if that matches the schema. Persist at minimum the encrypted secret, enabled state, and a last accepted time step (or equivalent replay guard). Keep enrollment state distinct from enabled state. Apply the schema change with the project's normal EF Core migration workflow.

Recommended setup sequence:

1. Require an authenticated session and recent password re-authentication for sensitive MFA changes.
2. Generate a new secret and save it as **pending**, encrypted with a key managed outside the database (for example, a cloud key service or ASP.NET Core Data Protection configured for shared production key storage).
3. Build an `otpauth://totp/{issuer}:{account}?secret=...&issuer=...` provisioning URI with a stable product issuer and the user's account label. Encode the URI locally as a PNG QR image using a QR library such as QRCoder. Return an image data URL or image response from the authenticated setup endpoint, and show it once over HTTPS. The QR image contains the shared secret: do not log it, put it in analytics, exception messages, cache keys, or general profile responses. If a manual-entry secret is also needed, show it only in the same one-time enrollment response and treat it as equally sensitive.
4. Ask the user to enter a code. Verify it against the pending secret. On success, atomically mark MFA enabled and clear pending enrollment state. On failure, leave MFA disabled.

For example, a QRCoder infrastructure adapter can call `QRCodeGenerator.CreateQrCode(provisioningUri, QRCodeGenerator.ECCLevel.Q)`, then `new PngByteQRCode(data).GetGraphic(8)` to produce PNG bytes. Base64-encode those bytes as `data:image/png;base64,...` for a JSON response, or return them as `image/png`. Keep this behind an application-owned `IQrCodeService` contract. Generate the QR locally; a remote QR rendering service would disclose the TOTP secret to a third party. Never embed the secret in a URL to a third-party image host.

Never store the TOTP secret as plaintext merely because the database is private. Restrict access to encryption keys, support key rotation, and redact request/response bodies that might contain provisioning data. Show a recovery path while enrollment is being completed: generate one-time recovery codes, store only hashes, display them once, and invalidate each code when used.

## 4. Add endpoints and connect login

Use routes consistent with the existing API; a representative surface is:

```text
POST /api/me/mfa/totp/setup       authenticated; creates pending setup and returns QR image
POST /api/me/mfa/totp/confirm     authenticated; confirms code and enables
DELETE /api/me/mfa/totp           authenticated + recent re-authentication
POST /api/auth/login              password check; returns session or MFA challenge
POST /api/auth/mfa/totp           verifies code for the MFA challenge
```

Do not accept a user ID from the body for setup, confirm, or disable. Derive the principal from the authenticated identity. For setup, return a QR/provisioning payload only to that user and only as needed; do not return the raw secret again after confirmation.

On login, branch only after the password check:

```text
password invalid                 -> generic login failure
password valid, MFA disabled     -> issue normal session
password valid, MFA enabled      -> issue short-lived MFA-only challenge
valid TOTP + valid challenge     -> consume challenge, issue normal session
otherwise                        -> generic MFA failure; count/rate-limit attempt
```

The challenge should be signed or stored server-side, expire quickly, be single-use, and authorize no ordinary API operations. Bind it to the user and intended login context; do not treat a normal access token with a special claim as equivalent unless every authorization path enforces the restriction. Consume the challenge and record the accepted TOTP time step atomically to prevent replay and concurrent duplicate redemption. Keep access and refresh token issuance in the existing token service.

## 5. Validate the integration

Run the repository's normal build and test commands after adapting the feature. At minimum, cover these scenarios in tests or a manual API client session:

- New secret is random and produces a valid provisioning URI/QR payload.
- Correct current code confirms enrollment; wrong code does not enable MFA.
- Password-only login for an MFA-enabled user yields only a restricted challenge.
- Password-only or setup-only sessions cannot call ordinary protected endpoints before successful MFA verification.
- Correct TOTP plus a valid challenge yields the normal session; wrong, expired, reused, or already-consumed challenges do not.
- An accepted TOTP cannot be replayed within the same time step; throttling applies after repeated failures.
- Disabled MFA no longer gates login; disabling requires a second factor or recent re-authentication according to policy.
- Logs, API responses, and persistence do not expose plaintext secrets or recovery codes.

Use the public reference app as a working example: clone [TotpCleanArch](https://github.com/mak-thevar/TotpCleanArch), open `TotpCleanArch.sln`, configure its PostgreSQL credentials using the AppHost user-secrets instructions in its README, and run the AppHost with Docker available. Its README describes registration, TOTP setup, and verification through Swagger. The repository is a .NET 8 Clean Architecture sample with EF Core/PostgreSQL, Otp.NET, Docker, Aspire, and Serilog; Aspire and PostgreSQL are example infrastructure choices, not requirements for adding TOTP to another API.

## Security and implementation notes

- TOTP adds a possession factor but is susceptible to real-time phishing. Use HTTPS, secure cookies or carefully managed bearer tokens, and consider phishing-resistant WebAuthn/passkeys for higher-risk systems.
- Never log one-time codes, secrets, provisioning URIs, recovery codes, or challenge tokens.
- Use generic authentication errors to reduce account enumeration. Rate-limit both password and MFA endpoints.
- Set enrollment and MFA challenges to expire; invalidate pending secrets when replaced. Require re-authentication and notify users when MFA is enabled, disabled, or reset.
- Provide recovery codes and a verified account recovery process before making MFA mandatory. Recovery must not become an easier bypass than MFA.
- Ensure the database update that consumes a challenge and records the time step is concurrency-safe (transaction/unique constraint/conditional update as appropriate).

## Source material

- [Implementing T-OTP MFA in .NET 8 with Clean Architecture](https://blog.mak-thevar.dev/mfa-dotnet-aspire-7c902ae0aa90) — overview and Otp.NET service example.
- [mak-thevar/TotpCleanArch](https://github.com/mak-thevar/TotpCleanArch) — public .NET 8 working example and project structure.
