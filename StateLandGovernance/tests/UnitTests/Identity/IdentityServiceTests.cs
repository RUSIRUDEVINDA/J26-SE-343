using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Security;
using StateLandGovernance.Identity.Services;

namespace StateLandGovernance.UnitTests.Identity;

public sealed class IdentityServiceTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private static readonly string NewPw = Harness.Secret(), ResetPw = Harness.Secret(), LegacyPw = Harness.Secret(), UniquePw = Harness.Secret(), UniqueWrongPw = Harness.Secret();
    private static readonly RequestContext Ctx = new("127.0.0.1", "tests", "corr");
    private Harness NewHarness() => new(fixture);

    [RequiresPostgresFact]
    public async Task SignIn_Succeeds_ReturnsTokensAndStoresOnlyHashedRefresh()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        var r = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        Assert.Equal(SignInStatus.Success, r.Status);
        Assert.Equal(h.Clock.GetUtcNow().AddMinutes(15), r.Access!.ExpiresAt);
        var row = await db.RefreshTokens.AsNoTracking().SingleAsync(t => t.UserId == r.User!.Id);
        Assert.NotEqual(r.RefreshToken, Convert.ToBase64String(row.TokenHash));
        Assert.Equal(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(r.RefreshToken!)), row.TokenHash);
    }

    [RequiresPostgresFact]
    public async Task LegacyHash_IsUpgradedToCurrentIterationsOnFirstSuccessfulSignIn()
    {
        var h = NewHarness(); var name = Harness.NewName();
        var salt = RandomNumberGenerator.GetBytes(16);
        var legacy = Rfc2898DeriveBytes.Pbkdf2(LegacyPw, salt, 100_000, HashAlgorithmName.SHA256, 32);
        var (db, identity, admin) = h.Scope(); await using var _d = db;
        await admin.ImportLegacyAsync(new LegacyAccount(Guid.NewGuid(), name, "L", "Officer", "Officer", "DS", null,
            Convert.ToBase64String(salt), Convert.ToBase64String(legacy), false), "test", false);
        var before = (await db.Users.AsNoTracking().SingleAsync(u => u.NormalizedUsername == name)).PasswordHash;
        Assert.Contains("$100000$", before);
        Assert.Equal(SignInStatus.InvalidCredentials, (await identity.SignInAsync(name, "wrong wrong wrong", Ctx)).Status);
        Assert.Contains("$100000$", (await db.Users.AsNoTracking().SingleAsync(u => u.NormalizedUsername == name)).PasswordHash);
        Assert.Equal(SignInStatus.Success, (await identity.SignInAsync(name, LegacyPw, Ctx)).Status);
        var after = (await db.Users.AsNoTracking().SingleAsync(u => u.NormalizedUsername == name)).PasswordHash;
        Assert.StartsWith("pbkdf2-sha256$600000$", after);
        Assert.Equal(SignInStatus.Success, (await identity.SignInAsync(name, LegacyPw, Ctx)).Status);
        Assert.Contains(await db.LoginEvents.AsNoTracking().Where(e => e.EventType == LoginEventTypes.PasswordUpgraded).ToListAsync(), e => e.UsernameAttempted == name);
    }

    [RequiresPostgresFact]
    public async Task Lockout_FiveFailuresLockForFifteenMinutes_ThenDoubles_AndSuccessResets()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        for (var i = 0; i < 4; i++) Assert.Equal(SignInStatus.InvalidCredentials, (await identity.SignInAsync(name, "bad password " + i, Ctx)).Status);
        var fifth = await identity.SignInAsync(name, "bad password 5", Ctx);
        Assert.Equal(SignInStatus.LockedOut, fifth.Status);
        Assert.Equal(h.Clock.GetUtcNow().AddMinutes(15), fifth.RetryAfter);
        // right password is refused while locked
        Assert.Equal(SignInStatus.LockedOut, (await identity.SignInAsync(name, Harness.GoodPassword, Ctx)).Status);
        h.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        // second round: doubles to 30 minutes
        for (var i = 0; i < 4; i++) await identity.SignInAsync(name, "bad again " + i, Ctx);
        var second = await identity.SignInAsync(name, "bad again 5", Ctx);
        Assert.Equal(SignInStatus.LockedOut, second.Status);
        Assert.Equal(h.Clock.GetUtcNow().AddMinutes(30), second.RetryAfter);
        h.Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(SignInStatus.Success, (await identity.SignInAsync(name, Harness.GoodPassword, Ctx)).Status);
        var u = await db.Users.AsNoTracking().SingleAsync(x => x.NormalizedUsername == name);
        Assert.Equal((0, 0, null), (u.FailedLoginCount, u.LockoutLevel, u.LockedUntil));
    }

    [RequiresPostgresFact]
    public async Task UnknownUser_GetsSameResultAndComparableCost_AsWrongPassword()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        await identity.SignInAsync(name, "warm up warm up", Ctx); // JIT + dummy hash
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var known = await identity.SignInAsync(name, "wrong wrong wrong", Ctx); var knownMs = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        var unknown = await identity.SignInAsync("nobody" + Harness.NewName(), "wrong wrong wrong", Ctx); var unknownMs = sw.Elapsed.TotalMilliseconds;
        Assert.Equal(known.Status, unknown.Status);
        Assert.Null(unknown.Access); Assert.Null(unknown.RefreshToken);
        Assert.True(unknownMs > knownMs * 0.5, $"unknown {unknownMs:F0}ms vs known {knownMs:F0}ms: unknown users must pay the hash cost");
    }

    [RequiresPostgresFact]
    public async Task Refresh_Rotates_AndReusingAnOldToken_RevokesTheWholeFamily()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        var signIn = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        var r1 = await identity.RefreshAsync(signIn.RefreshToken, Ctx);
        Assert.Equal(RefreshStatus.Success, r1.Status);
        Assert.NotEqual(signIn.RefreshToken, r1.RefreshToken);
        var family = (await db.RefreshTokens.AsNoTracking().Where(t => t.UserId == signIn.User!.Id).ToListAsync()).Select(t => t.FamilyId).Distinct().Single();
        Assert.True(await identity.IsSessionActiveAsync(family, signIn.User!.Id, signIn.User.Role));
        // replay the already-rotated token
        Assert.Equal(RefreshStatus.ReuseDetected, (await identity.RefreshAsync(signIn.RefreshToken, Ctx)).Status);
        // the newest token is now dead as well, and the session check fails
        Assert.Equal(RefreshStatus.Rejected, (await identity.RefreshAsync(r1.RefreshToken, Ctx)).Status);
        Assert.False(await identity.IsSessionActiveAsync(family, signIn.User.Id, signIn.User.Role));
        Assert.Contains(await db.LoginEvents.AsNoTracking().ToListAsync(), e => e.EventType == LoginEventTypes.RefreshReuseDetected && e.UserId == signIn.User.Id);
    }

    [RequiresPostgresFact]
    public async Task Refresh_ConcurrentDoubleUse_YieldsExactlyOneSuccess()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        var token = (await identity.SignInAsync(name, Harness.GoodPassword, Ctx)).RefreshToken;
        async Task<RefreshStatus> Attempt() { var (d, i, _) = h.Scope(); await using var _x = d; return (await i.RefreshAsync(token, Ctx)).Status; }
        var results = await Task.WhenAll(Attempt(), Attempt(), Attempt());
        Assert.Equal(1, results.Count(x => x == RefreshStatus.Success));
    }

    [RequiresPostgresFact]
    public async Task Refresh_ExpiresAfterIdleWindow_AndAtTheAbsoluteLimit()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        var s = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        h.Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(RefreshStatus.Rejected, (await identity.RefreshAsync(s.RefreshToken, Ctx)).Status); // idle 30 min
        var s2 = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        var token = s2.RefreshToken; DateTimeOffset? lastExpiry = null;
        for (var i = 0; i < 20; i++) // keep refreshing every 25 minutes
        {
            h.Clock.Advance(TimeSpan.FromMinutes(25));
            var r = await identity.RefreshAsync(token, Ctx);
            if (r.Status != RefreshStatus.Success) break;
            token = r.RefreshToken; lastExpiry = r.RefreshExpiresAt;
        }
        Assert.True(lastExpiry <= s2.RefreshExpiresAt!.Value.AddHours(8) && h.Clock.GetUtcNow() >= s2.RefreshExpiresAt.Value.AddMinutes(-30));
        h.Clock.Advance(TimeSpan.FromHours(9));
        Assert.Equal(RefreshStatus.Rejected, (await identity.RefreshAsync(token, Ctx)).Status); // absolute 8 h
    }

    [RequiresPostgresFact]
    public async Task SignOut_RevokesTheFamily_AndTheRefreshTokenStopsWorking()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        var s = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        var family = (await db.RefreshTokens.AsNoTracking().SingleAsync(t => t.UserId == s.User!.Id)).FamilyId;
        Assert.True(await identity.SignOutAsync(family, s.User!.Id, Ctx));
        Assert.False(await identity.IsSessionActiveAsync(family, s.User.Id, s.User.Role));
        Assert.Equal(RefreshStatus.Rejected, (await identity.RefreshAsync(s.RefreshToken, Ctx)).Status);
    }

    [RequiresPostgresFact]
    public async Task DisabledUser_CannotSignIn_AndExistingSessionsAreRevoked()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, admin) = h.Scope(); await using var _d = db;
        var s = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        var family = (await db.RefreshTokens.AsNoTracking().SingleAsync(t => t.UserId == s.User!.Id)).FamilyId;
        await admin.SetActiveAsync(name, false, "test");
        Assert.False(await identity.IsSessionActiveAsync(family, s.User!.Id, s.User.Role));
        Assert.Equal(SignInStatus.InvalidCredentials, (await identity.SignInAsync(name, Harness.GoodPassword, Ctx)).Status);
    }

    [RequiresPostgresFact]
    public async Task ChangePassword_ChecksCurrent_AppliesPolicy_AndRevokesOtherSessions()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        var a = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        var b = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        var families = await db.RefreshTokens.AsNoTracking().Where(t => t.UserId == a.User!.Id).Select(t => t.FamilyId).Distinct().ToListAsync();
        var fa = (await db.RefreshTokens.AsNoTracking().SingleAsync(t => t.TokenHash == SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(a.RefreshToken!)))).FamilyId;
        Assert.Equal(ChangePasswordStatus.WrongCurrentPassword, (await identity.ChangePasswordAsync(a.User!.Id, "nope nope nope nope", NewPw, fa, Ctx)).Status);
        Assert.Equal(ChangePasswordStatus.PolicyViolation, (await identity.ChangePasswordAsync(a.User.Id, Harness.GoodPassword, "short", fa, Ctx)).Status);
        Assert.Equal(ChangePasswordStatus.PolicyViolation, (await identity.ChangePasswordAsync(a.User.Id, Harness.GoodPassword, Harness.GoodPassword, fa, Ctx)).Status);
        Assert.Equal(ChangePasswordStatus.Success, (await identity.ChangePasswordAsync(a.User.Id, Harness.GoodPassword, NewPw, fa, Ctx)).Status);
        Assert.True(await identity.IsSessionActiveAsync(fa, a.User.Id, a.User.Role));
        var fb = families.Single(f => f != fa);
        Assert.False(await identity.IsSessionActiveAsync(fb, a.User.Id, a.User.Role));
        Assert.Equal(RefreshStatus.Rejected, (await identity.RefreshAsync(b.RefreshToken, Ctx)).Status);
        Assert.Equal(SignInStatus.InvalidCredentials, (await identity.SignInAsync(name, Harness.GoodPassword, Ctx)).Status);
        Assert.Equal(SignInStatus.Success, (await identity.SignInAsync(name, NewPw, Ctx)).Status);
    }

    [RequiresPostgresFact]
    public async Task ResetPassword_RevokesSessions_ClearsLockout_AndCanForceChange()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, admin) = h.Scope(); await using var _d = db;
        var s = await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        for (var i = 0; i < 5; i++) await identity.SignInAsync(name, "bad bad bad bad " + i, Ctx);
        await admin.ResetPasswordAsync(name, ResetPw, true, "test");
        Assert.Equal(RefreshStatus.Rejected, (await identity.RefreshAsync(s.RefreshToken, Ctx)).Status);
        var again = await identity.SignInAsync(name, ResetPw, Ctx);
        Assert.Equal(SignInStatus.Success, again.Status);
        Assert.True(again.User!.MustChangePassword);
        await Assert.ThrowsAsync<IdentityAdminException>(() => admin.ResetPasswordAsync(name, "short", false, "test"));
    }

    [RequiresPostgresFact]
    public async Task LoginEvents_AreAppendOnly_ByTheDbContext_AndByTheDatabase()
    {
        var h = NewHarness(); var name = await h.NewUserAsync();
        var (db, identity, _) = h.Scope(); await using var _d = db;
        await identity.SignInAsync(name, Harness.GoodPassword, Ctx);
        var ev = await db.LoginEvents.FirstAsync();
        ev.EventType = "tampered";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        db.LoginEvents.Remove(await db.LoginEvents.FirstAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        // the database refuses even raw SQL
        foreach (var sql in new[] { "UPDATE auth.login_events SET event_type='x'", "DELETE FROM auth.login_events", "TRUNCATE auth.login_events" })
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync(sql));
            Assert.Contains("append-only", (ex as PostgresException ?? ex.InnerException as PostgresException)?.MessageText ?? ex.ToString());
        }
        Assert.True(await db.LoginEvents.AnyAsync());
    }

    [RequiresPostgresFact]
    public async Task Events_NeverContainPasswordsOrTokens_AndListUsersExposesNoHash()
    {
        var h = NewHarness(); var name = await h.NewUserAsync(password: UniquePw);
        var (db, identity, admin) = h.Scope(); await using var _d = db;
        var s = await identity.SignInAsync(name, UniquePw, Ctx);
        await identity.SignInAsync(name, UniqueWrongPw, Ctx);
        var all = string.Join("|", (await db.LoginEvents.AsNoTracking().ToListAsync()).Select(e => e.Detail + e.UsernameAttempted + e.UserAgent));
        Assert.DoesNotContain(UniquePw, all);
        Assert.DoesNotContain(UniqueWrongPw, all);
        Assert.DoesNotContain(s.RefreshToken!, all);
        Assert.DoesNotContain(typeof(UserSummary).GetProperties(), p => p.Name.Contains("Hash", StringComparison.OrdinalIgnoreCase) && p.Name != "NeedsHashUpgrade");
    }

    [RequiresPostgresFact]
    public async Task CreateUser_ValidatesRoleInstitutionPolicyAndUniqueness()
    {
        var h = NewHarness();
        var (db, _, admin) = h.Scope(); await using var _d = db;
        var n = Harness.NewName();
        await Assert.ThrowsAsync<IdentityAdminException>(() => admin.CreateUserAsync(new NewUser(null, n, "x", "Root", null), Harness.GoodPassword, "t"));
        await Assert.ThrowsAsync<IdentityAdminException>(() => admin.CreateUserAsync(new NewUser(null, n, "x", "Officer", null), Harness.GoodPassword, "t"));
        await Assert.ThrowsAsync<IdentityAdminException>(() => admin.CreateUserAsync(new NewUser(null, n, "x", "Applicant", null), "short", "t"));
        var user = await admin.CreateUserAsync(new NewUser(null, n, "x", "Applicant", null), Harness.GoodPassword, "t");
        await Assert.ThrowsAsync<IdentityAdminException>(() => admin.CreateUserAsync(new NewUser(null, n.ToUpperInvariant(), "x", "Applicant", null), Harness.GoodPassword, "t"));
        await Assert.ThrowsAsync<IdentityAdminException>(() => admin.CreateUserAsync(new NewUser(user.Id, Harness.NewName(), "x", "Applicant", null), Harness.GoodPassword, "t"));
    }

    [RequiresPostgresFact]
    public async Task ImportLegacy_PreservesActorId_IsIdempotent_AndFlagsMustChange()
    {
        var h = NewHarness(); var name = Harness.NewName(); var actor = Guid.NewGuid();
        var (db, _, admin) = h.Scope(); await using var _d = db;
        var acct = new LegacyAccount(actor, name, "N", "DS Officer", "Officer", "DS", "/x", "AAAAAAAAAAAAAAAAAAAAAA==", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", false);
        Assert.Equal(ImportOutcome.Created, await admin.ImportLegacyAsync(acct, "t", false));
        Assert.Equal(ImportOutcome.AlreadyExists, await admin.ImportLegacyAsync(acct, "t", false));
        var u = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor);
        Assert.True(u.MustChangePassword); Assert.Equal("/x", u.HomePath);
    }
}
