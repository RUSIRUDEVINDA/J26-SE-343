using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Services;

namespace StateLandGovernance.Api.Identity;

/// <summary>Standard login endpoints. Present only when Identity:Mode is Dual or Standard (see RemoveIdentityControllerConvention).</summary>
[ApiController]
[Route("api/identity")]
[EnableCors(IdentityHostRegistration.CorsPolicy)]
public sealed class IdentityController(
    IdentityService identity,
    IdentityRegistrationService registration,
    PermissionService permissions,
    IOptions<IdentityOptions> options) : ControllerBase
{
    public sealed record SignInRequest(string? Username, string? Password);
    public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
    public sealed record SignUpRequest(string? Email, string? Password, string? DisplayName);
    public sealed record VerifyEmailRequest(string? Token);
    public sealed record ResendVerificationRequest(string? Email);

    private IdentityOptions Settings => options.Value;
    private string RefreshPath => "/api/identity/refresh";

    [HttpGet("status"), AllowAnonymous]
    public IActionResult Status() => Ok(new { enabled = true, mode = Settings.Mode.ToString() });

    [HttpPost("sign-in"), AllowAnonymous]
    public async Task<IActionResult> SignIn([FromBody] SignInRequest request, CancellationToken ct)
    {
        NoStore();
        var result = await identity.SignInAsync(request.Username, request.Password, Context(), ct);
        switch (result.Status)
        {
            case SignInStatus.Success:
                SetRefreshCookie(result.RefreshToken!, result.RefreshExpiresAt!.Value);
                return Ok(await SessionAsync(result.User!, result.Access!, ct));
            case SignInStatus.LockedOut:
                return Locked(result.RetryAfter);
            default:
                return Unauthorized(new ProblemDetails { Status = 401, Title = "Sign-in failed", Detail = "Incorrect username or password." });
        }
    }

    [HttpPost("sign-up"), AllowAnonymous]
    public async Task<IActionResult> SignUp([FromBody] SignUpRequest request, CancellationToken ct)
    {
        NoStore();
        var result = await registration.SignUpAsync(request.Email, request.Password, request.DisplayName, Context(), ct);
        return result.Status switch
        {
            SignUpStatus.Accepted => Accepted(new { message = "Check your email to confirm your account before signing in." }),
            SignUpStatus.EmailInUse => Conflict(new ProblemDetails { Status = 409, Title = "Email already registered", Detail = "An account with this email already exists." }),
            SignUpStatus.PolicyViolation => BadRequest(new ProblemDetails { Status = 400, Title = "Sign-up not accepted", Detail = result.Reason }),
            _ => BadRequest(),
        };
    }

    [HttpPost("verify-email"), AllowAnonymous]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request, CancellationToken ct)
    {
        NoStore();
        var result = await registration.VerifyEmailAsync(request.Token, Context(), ct);
        return result.Status switch
        {
            VerifyEmailStatus.Success => Ok(new { message = "Email confirmed. You can sign in now." }),
            VerifyEmailStatus.AlreadyVerified => Ok(new { message = "Email was already confirmed." }),
            _ => BadRequest(new ProblemDetails { Status = 400, Title = "Invalid link", Detail = "This verification link is invalid or has expired." }),
        };
    }

    [HttpPost("resend-verification"), AllowAnonymous]
    public async Task<IActionResult> ResendVerification([FromBody] ResendVerificationRequest request, CancellationToken ct)
    {
        NoStore();
        await registration.ResendVerificationAsync(request.Email, Context(), ct);
        return Accepted(new { message = "If that email is registered and not yet confirmed, a new message was sent." });
    }

    [HttpPost("refresh"), AllowAnonymous]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        NoStore();
        if (!CookieRequestAllowed()) return StatusCode(StatusCodes.Status403Forbidden);
        var token = Request.Cookies[Settings.CookieName];
        var result = await identity.RefreshAsync(token, Context(), ct);
        if (result.Status != RefreshStatus.Success)
        {
            ClearRefreshCookie();
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Session expired", Detail = "Please sign in again." });
        }
        SetRefreshCookie(result.RefreshToken!, result.RefreshExpiresAt!.Value);
        return Ok(await SessionAsync(result.User!, result.Access!, ct));
    }

    [HttpPost("sign-out"), Authorize]
    public async Task<IActionResult> SignOutSession(CancellationToken ct)
    {
        NoStore();
        if (!CookieRequestAllowed()) return StatusCode(StatusCodes.Status403Forbidden);
        if (!TryIdentity(out var user, out var family)) return Unauthorized();
        await identity.SignOutAsync(family, user, Context(), ct);
        ClearRefreshCookie();
        return NoContent();
    }

    [HttpPost("change-password"), Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        NoStore();
        if (!TryIdentity(out var user, out var family)) return Unauthorized();
        var result = await identity.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword, family, Context(), ct);
        return result.Status switch
        {
            ChangePasswordStatus.Success => NoContent(),
            ChangePasswordStatus.LockedOut => Locked(result.RetryAfter),
            ChangePasswordStatus.PolicyViolation => BadRequest(new ProblemDetails { Status = 400, Title = "Password not accepted", Detail = result.Reason }),
            ChangePasswordStatus.WrongCurrentPassword => BadRequest(new ProblemDetails { Status = 400, Title = "Password not accepted", Detail = "The current password is incorrect." }),
            _ => Unauthorized(),
        };
    }

    [HttpGet("me"), Authorize]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        NoStore();
        if (!TryIdentity(out var userId, out _)) return Unauthorized();
        var user = await identity.FindUserAsync(userId, ct);
        return user == null ? Unauthorized() : Ok(await ViewAsync(user, ct));
    }

    // ---- helpers ----

    private bool TryIdentity(out Guid user, out Guid family)
    {
        family = Guid.Empty;
        var subject = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(subject, out user) && Guid.TryParse(User.FindFirstValue(LandIntelligenceAccessTokenIssuer.SessionClaim), out family);
    }

    /// <summary>Cookie-carrying calls need a custom header (not sendable by a plain cross-site form) and, when present, an allowed Origin.</summary>
    private bool CookieRequestAllowed()
    {
        if (Request.Headers["X-Requested-With"] != "slg") return false;
        var origin = Request.Headers.Origin.ToString();
        return origin.Length == 0 || Settings.AllowedOrigins.Contains(origin, StringComparer.Ordinal);
    }

    private RequestContext Context() => new(
        HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString(),
        Request.Headers["X-Correlation-ID"].FirstOrDefault() ?? HttpContext.TraceIdentifier);

    private void NoStore() => Response.Headers.CacheControl = "no-store";

    private void SetRefreshCookie(string token, DateTimeOffset expiresAt) =>
        Response.Cookies.Append(Settings.CookieName, token, new CookieOptions
        {
            HttpOnly = true, Secure = Settings.CookieSecure, SameSite = SameSiteMode.Lax, Path = RefreshPath,
            Expires = expiresAt, IsEssential = true,
        });

    private void ClearRefreshCookie() =>
        Response.Cookies.Delete(Settings.CookieName, new CookieOptions
        {
            HttpOnly = true, Secure = Settings.CookieSecure, SameSite = SameSiteMode.Lax, Path = RefreshPath,
        });

    private IActionResult Locked(DateTimeOffset? until)
    {
        var seconds = until is { } u ? Math.Max(1, (int)Math.Ceiling((u - DateTimeOffset.UtcNow).TotalSeconds)) : 900;
        Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return StatusCode(StatusCodes.Status429TooManyRequests, new ProblemDetails
        {
            Status = 429, Title = "Account temporarily locked", Detail = "Too many failed attempts. Try again later.",
        });
    }

    private async Task<object> SessionAsync(UserAccount user, AccessToken access, CancellationToken ct) => new
    {
        accessToken = access.Token, expiresAtUtc = access.ExpiresAt, user = await ViewAsync(user, ct),
    };

    /// <summary>Same field names as the development sign-in session so the web can adopt it without a new shape.</summary>
    private async Task<object> ViewAsync(UserAccount user, CancellationToken ct)
    {
        var permissionList = await permissions.GetActivePermissionsAsync(user.Id, ct);
        return new
        {
            username = user.Username,
            displayName = user.DisplayName,
            role = user.DisplayRole ?? user.Role,
            tokenRole = user.Role,
            institution = user.InstitutionCode,
            actorId = user.Id,
            caseId = "",
            reference = "",
            home = IdentityService.HomeFor(user),
            mustChangePassword = user.MustChangePassword,
            email = user.Email,
            emailConfirmed = user.EmailConfirmedAt != null,
            permissions = permissionList,
        };
    }
}
