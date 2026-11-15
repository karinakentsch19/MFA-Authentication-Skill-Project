# TOTP MFA Demo API

An ASP.NET Core 8 demo of password authentication with authenticator-app TOTP MFA. User accounts and MFA enrollment state persist in a local JSON file; users can enroll and confirm TOTP, sign in with a short-lived second-factor challenge, and disable MFA with a current code.

## Run

From this directory:

```powershell
dotnet run --launch-profile http
```

The HTTP development profile listens at `http://localhost:5291` and launches Swagger UI at [http://localhost:5291/swagger](http://localhost:5291/swagger).

## Try the flow in Swagger

1. Register with `POST /api/auth/register` (password must be at least 12 characters), then log in with `POST /api/auth/login`.
2. For an account without TOTP, password login sets an enrollment-only cookie and returns `requiresMfaSetup: true`. It cannot access ordinary protected endpoints. Call `POST /api/auth/me/mfa/totp/setup`; Swagger displays the QR image below the JSON response. API clients can read the `qrCodeDataUrl` PNG field directly.
3. Call `POST /api/auth/me/mfa/totp/confirm` with the current six-digit code. A successful confirmation enables MFA and replaces the enrollment-only cookie with a fully authorized session.
4. For a TOTP-enabled account, login returns a five-minute `challengeToken` and does not set an authenticated cookie. Call `POST /api/auth/mfa/totp` with the challenge token and current code to finish signing in.
5. Use `GET /api/auth/me` or `GET /WeatherForecast` only after MFA confirmation. Disable MFA with `DELETE /api/auth/me/mfa/totp` and a current code; this signs the session out, and the next login requires enrollment again before protected access.

The API accepts a 30-second TOTP window with one step of clock drift in either direction, rejects a previously accepted step, allows at most five attempts per MFA challenge, and rate-limits password/MFA login endpoints per IP. All `[Authorize]` endpoints require an MFA-verified session. Passwords are hashed with ASP.NET Core's `PasswordHasher<DemoUser>`.

## Structure

- `Features/Auth/` — auth endpoints, account model, TOTP generation/verification, and enrollment/challenge flows.
- `Infrastructure/Users/` — JSON file user store and password-hasher registration.
- `Swagger/AuthorizeOperationFilter.cs` — cookie security metadata for protected operations.
- `Program.cs` — dependency injection, cookie authentication, rate limiting, authorization, and OpenAPI setup.

## Demo scope

User records are stored in `App_Data/users.json` by default (configurable through `Storage:UserFile`); the file is excluded from source control. Passwords remain one-way hashed, and pending/active TOTP secrets are Data Protection encrypted before they are written. Protect the file and the machine's Data Protection key ring, and back them up together. Login challenges and rate-limit counters remain in memory and reset on restart. The QR image contains the TOTP secret and must be treated like a password. This demo does not include recovery codes or recent-password reauthentication for MFA changes. For production, use managed/rotatable keys, recovery and account-recovery flows, reauthentication for enrollment/disable, HTTPS and appropriate CSRF protections, and distributed rate limiting.
