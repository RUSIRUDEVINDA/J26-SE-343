using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Persistence;
using StateLandGovernance.Identity.Security;

namespace StateLandGovernance.Identity.Services;

public enum SignUpStatus { Accepted, EmailInUse, PolicyViolation }

public sealed record SignUpResult(SignUpStatus Status, string? Reason = null);

public enum VerifyEmailStatus { Success, InvalidOrExpired, AlreadyVerified }

public sealed record VerifyEmailResult(VerifyEmailStatus Status);

public sealed class IdentityRegistrationService(
    AuthDbContext db,
    PermissionService permissions,
    IEmailSender email,
    IOptions<EmailSenderOptions> emailOptions,
    TimeProvider clock)
{
    private const int VerificationHours = 48;

    public async Task<SignUpResult> SignUpAsync(
        string? emailAddress,
        string? password,
        string? displayName,
        RequestContext ctx,
        CancellationToken ct = default)
    {
        if (EmailAddressPolicy.Validate(emailAddress) is { } emailProblem)
            return new(SignUpStatus.PolicyViolation, emailProblem);
        if (PasswordPolicy.Validate(password ?? "", emailAddress ?? "") is { } pwProblem)
            return new(SignUpStatus.PolicyViolation, pwProblem);

        var emailNorm = EmailAddressPolicy.Normalize(emailAddress!);
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == emailNorm || u.NormalizedUsername == emailNorm, ct))
            return new(SignUpStatus.EmailInUse);

        var now = clock.GetUtcNow();
        var id = Guid.NewGuid();
        var name = string.IsNullOrWhiteSpace(displayName) ? emailAddress!.Trim() : displayName.Trim();
        var user = new UserAccount
        {
            Id = id,
            Username = emailAddress!.Trim(),
            NormalizedUsername = IdentityService.Normalize(emailAddress),
            Email = emailAddress.Trim(),
            NormalizedEmail = emailNorm,
            EmailConfirmedAt = now,
            DisplayName = name,
            DisplayRole = "Applicant",
            Role = IdentityRoles.Applicant,
            HomePath = "/",
            Status = UserStatus.Active,
            PasswordHash = PasswordHasher.Hash(password!),
            PasswordChangedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = "self-registration",
        };
        db.Users.Add(user);
        db.LoginEvents.Add(new LoginEvent
        {
            Id = LoginEventIds.New(),
            OccurredAt = now,
            UserId = id,
            UsernameAttempted = emailNorm,
            EventType = LoginEventTypes.SignUp,
            Ip = ctx.Ip,
            UserAgent = ctx.UserAgent,
            CorrelationId = ctx.CorrelationId,
        });
        await db.SaveChangesAsync(ct);

        await permissions.GrantManyAsync(id, PlatformPermissions.ApplicantSignUpDefaults, "sign-up", ct);
        return new(SignUpStatus.Accepted);
    }

    public async Task<VerifyEmailResult> VerifyEmailAsync(string? token, RequestContext ctx, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) return new(VerifyEmailStatus.InvalidOrExpired);
        var hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));
        var row = await db.EmailVerificationTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        var now = clock.GetUtcNow();
        if (row == null || row.UsedAt != null || row.ExpiresAt <= now) return new(VerifyEmailStatus.InvalidOrExpired);

        var user = await db.Users.SingleAsync(u => u.Id == row.UserId, ct);
        if (user.EmailConfirmedAt != null)
        {
            row.UsedAt = now;
            await db.SaveChangesAsync(ct);
            return new(VerifyEmailStatus.AlreadyVerified);
        }

        user.EmailConfirmedAt = now;
        user.UpdatedAt = now;
        row.UsedAt = now;
        db.LoginEvents.Add(new LoginEvent
        {
            Id = LoginEventIds.New(),
            OccurredAt = now,
            UserId = user.Id,
            UsernameAttempted = user.NormalizedEmail,
            EventType = LoginEventTypes.EmailVerified,
            Ip = ctx.Ip,
            UserAgent = ctx.UserAgent,
            CorrelationId = ctx.CorrelationId,
        });
        await db.SaveChangesAsync(ct);
        return new(VerifyEmailStatus.Success);
    }

    public async Task<bool> ResendVerificationAsync(string? emailAddress, RequestContext ctx, CancellationToken ct = default)
    {
        if (EmailAddressPolicy.Validate(emailAddress) is not null) return true;
        var norm = EmailAddressPolicy.Normalize(emailAddress!);
        var user = await db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == norm, ct);
        if (user == null || user.EmailConfirmedAt != null) return true;

        await IssueVerificationEmailAsync(user, ct);
        var now = clock.GetUtcNow();
        db.LoginEvents.Add(new LoginEvent
        {
            Id = LoginEventIds.New(),
            OccurredAt = now,
            UserId = user.Id,
            UsernameAttempted = norm,
            EventType = LoginEventTypes.VerificationSent,
            Ip = ctx.Ip,
            UserAgent = ctx.UserAgent,
            CorrelationId = ctx.CorrelationId,
        });
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task IssueVerificationEmailAsync(UserAccount user, CancellationToken ct)
    {
        var plain = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(plain));
        var now = clock.GetUtcNow();
        db.EmailVerificationTokens.Add(new EmailVerificationToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = hash,
            ExpiresAt = now.AddHours(VerificationHours),
        });
        await db.SaveChangesAsync(ct);

        var link = $"{emailOptions.Value.WebBaseUrl.TrimEnd('/')}/identity/verify-email?token={Uri.EscapeDataString(plain)}";
        var body = $"Confirm your email for the State Land Lease system:\n\n{link}\n\nThis link expires in {VerificationHours} hours.";
        await email.SendAsync(user.Email, "Confirm your email address", body, $"<p><a href=\"{link}\">Confirm your email</a></p>", ct);
    }
}