using StateLandGovernance.Identity.Domain;

namespace StateLandGovernance.Identity.Services;

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>Issues the signed JWT. Implemented by the host, which owns the shared signing configuration.</summary>
public interface IAccessTokenIssuer
{
    AccessToken Issue(UserAccount user, Guid familyId, DateTimeOffset now, TimeSpan lifetime);
}

public sealed record RequestContext(string? Ip = null, string? UserAgent = null, string? CorrelationId = null);

public enum SignInStatus { Success, InvalidCredentials, LockedOut }

public sealed record SignInResult(
    SignInStatus Status,
    UserAccount? User = null,
    AccessToken? Access = null,
    string? RefreshToken = null,
    DateTimeOffset? RefreshExpiresAt = null,
    DateTimeOffset? RetryAfter = null);

public enum RefreshStatus { Success, Rejected, ReuseDetected }

public sealed record RefreshResult(
    RefreshStatus Status,
    UserAccount? User = null,
    AccessToken? Access = null,
    string? RefreshToken = null,
    DateTimeOffset? RefreshExpiresAt = null);

public enum ChangePasswordStatus { Success, WrongCurrentPassword, PolicyViolation, LockedOut, NotFound }

public sealed record ChangePasswordResult(ChangePasswordStatus Status, string? Reason = null, DateTimeOffset? RetryAfter = null);

public sealed record NewUser(
    Guid? ActorId, string Username, string DisplayName, string Role, string? InstitutionCode,
    string? DisplayRole = null, string? HomePath = null, string? Email = null);

public sealed record LegacyAccount(
    Guid ActorId, string Username, string DisplayName, string? DisplayRole, string Role, string? InstitutionCode,
    string? HomePath, string PasswordSalt, string PasswordHash, bool Disabled);

public enum ImportOutcome { Created, AlreadyExists }
