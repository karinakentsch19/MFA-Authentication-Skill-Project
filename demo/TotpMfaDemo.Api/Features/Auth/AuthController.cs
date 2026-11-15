using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TotpMfaDemo.Api.Features.Auth;

namespace TotpMfaDemo.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService authService, MfaService mfaService, TotpService totpService, IQrCodeService qrCodeService) : ControllerBase
{
    [HttpPost("register")]
    [ProducesResponseType<RegisterResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<RegisterResponse> Register(RegisterRequest request)
    {
        var (user, emailAlreadyExists) = authService.Register(request.Email, request.Password);
        if (emailAlreadyExists || user is null)
        {
            return Conflict(new { message = "An account with that email already exists." });
        }

        var response = new RegisterResponse("Account created. Sign in to continue.", ToResponse(user));
        return StatusCode(StatusCodes.Status201Created, response);
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        var user = authService.ValidateCredentials(request.Email, request.Password);
        if (user is null)
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        if (mfaService.IsEnabled(user))
        {
            var challenge = mfaService.CreateChallenge(user);
            return Ok(new LoginResponse("Enter your authenticator code to finish signing in.", RequiresMfa: true,
                ChallengeToken: challenge, ChallengeExpiresAt: DateTimeOffset.UtcNow.AddMinutes(5)));
        }

        await SignIn(user, mfaVerified: false);
        return Ok(new LoginResponse("Password accepted. Set up and confirm TOTP to access protected endpoints.", RequiresMfaSetup: true));
    }

    [HttpPost("mfa/totp")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<LoginResponse>> CompleteMfa(MfaChallengeRequest request)
    {
        if (!mfaService.CompleteChallenge(request.ChallengeToken, request.Code, out var user) || user is null)
            return Unauthorized(new { message = "Invalid or expired MFA challenge." });
        await SignIn(user, mfaVerified: true);
        return Ok(new LoginResponse("Signed in.", ToResponse(user)));
    }

    [HttpPost("me/mfa/totp/setup")]
    [Authorize(Policy = "MfaSetup")]
    [ProducesResponseType<TotpSetupResponse>(StatusCodes.Status200OK)]
    public ActionResult<TotpSetupResponse> BeginTotpSetup()
    {
        if (!TryGetCurrentUserId(out var userId)) return Unauthorized();
        var currentUser = authService.FindById(userId);
        if (currentUser is not null && mfaService.IsEnabled(currentUser))
            return Conflict(new { message = "TOTP is already enabled. Disable it with a current code before enrolling a replacement authenticator." });
        var setup = mfaService.BeginSetup(userId);
        return setup is null
            ? Unauthorized()
            : Ok(new TotpSetupResponse("Scan this QR code with your authenticator app, then confirm with a current code.", qrCodeService.CreatePngDataUrl(totpService.ProvisioningUri(currentUser!.Email, setup))));
    }

    [HttpPost("me/mfa/totp/confirm")]
    [Authorize(Policy = "MfaSetup")]
    public async Task<IActionResult> ConfirmTotpSetup(TotpCodeRequest request)
    {
        if (!TryGetCurrentUserId(out var userId)) return Unauthorized();
        if (!mfaService.ConfirmSetup(userId, request.Code))
            return BadRequest(new { message = "The code is invalid or no setup is pending." });
        var user = authService.FindById(userId);
        if (user is null) return Unauthorized();
        await SignIn(user, mfaVerified: true);
        return NoContent();
    }

    [HttpDelete("me/mfa/totp")]
    [Authorize]
    public async Task<IActionResult> DisableTotp(TotpCodeRequest request)
    {
        if (!TryGetCurrentUserId(out var userId)) return Unauthorized();
        if (!mfaService.Disable(userId, request.Code))
            return BadRequest(new { message = "The code is invalid or TOTP is not enabled." });
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<UserResponse> Me()
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var user = authService.FindById(userId);
        return user is null ? Unauthorized() : Ok(ToResponse(user));
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    private static UserResponse ToResponse(DemoUser user) => new(user.Id, user.Email);

    private bool TryGetCurrentUserId(out Guid userId) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private async Task SignIn(DemoUser user, bool mfaVerified)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(mfaVerified ? "mfa_verified" : "mfa_setup", "true")
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }
}
