using Microsoft.EntityFrameworkCore;
using StateLandGovernance.Identity.Persistence;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Services;

namespace IdentityAdmin;

public static class Program
{
    public const string ConnectionEnv = "IDENTITY_ADMIN_CONNECTION";

    public static async Task<int> Main(string[] args)
    {
        try
        {
            var command = CliArguments.Parse(args);
            var connection = Environment.GetEnvironmentVariable(ConnectionEnv)
                ?? Environment.GetEnvironmentVariable(IdentityConnection.MongoUriEnvironmentVariable);
            if (string.IsNullOrWhiteSpace(connection)) throw new CliUsageException(
                $"Set {ConnectionEnv} (PostgreSQL) or {IdentityConnection.MongoUriEnvironmentVariable} (MongoDB Atlas).");
            var actor = "cli:" + Environment.UserName;
            var optionsBuilder = new DbContextOptionsBuilder<AuthDbContext>();
            IdentityConnection.ConfigureDbContext(optionsBuilder, connection);
            await using var db = new AuthDbContext(optionsBuilder.Options);
            var identity = new IdentityService(db, new NoTokenIssuer(), Microsoft.Extensions.Options.Options.Create(new IdentityOptions()), TimeProvider.System);
            var permissions = new PermissionService(db, TimeProvider.System);
            var admin = new IdentityAdministration(db, identity, permissions, TimeProvider.System);
            return await Run(command, db, admin, permissions, actor, CancellationToken.None);
        }
        catch (CliUsageException e) { Console.Error.WriteLine("error: " + e.Message); Console.Error.WriteLine(Usage); return 2; }
        catch (IdentityAdminException e) { Console.Error.WriteLine("error: " + e.Message); return 1; }
        catch (Exception e) when (e is Npgsql.NpgsqlException or DbUpdateException)
        {
            // never echo connection strings or values
            Console.Error.WriteLine("error: database operation failed (" + e.GetType().Name + ").");
            return 1;
        }
    }

    public static async Task<int> Run(ParsedCommand cmd, AuthDbContext db, IdentityAdministration admin, PermissionService permissions, string actor, CancellationToken ct)
    {
        string Need(string key) => cmd.Options.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v)
            ? v : throw new CliUsageException($"Option '--{key}' is required.");

        switch (cmd.Name)
        {
            case "migrate":
                if (!cmd.Flags.Contains("yes")) throw new CliUsageException("migrate changes the database schema; re-run with --yes to confirm.");
                if (AuthDbContext.UseMongoStore)
                {
                    Console.WriteLine("MongoDB identity store: no EF migrations apply. Start the API once to ensure indexes, or bootstrap users with bootstrap-commissioner.");
                    return 0;
                }
                await db.Database.MigrateAsync(ct);
                Console.WriteLine("auth schema is up to date.");
                return 0;

            case "create-user":
            {
                Guid? actorId = cmd.Options.TryGetValue("actor-id", out var raw) ? (Guid.TryParse(raw, out var g) ? g : throw new CliUsageException("--actor-id must be a GUID.")) : null;
                var password = PasswordSource.Read(cmd.Options.GetValueOrDefault(CliArguments.PasswordEnvOption));
                var user = await admin.CreateUserAsync(new NewUser(actorId, Need("username"), cmd.Options.GetValueOrDefault("display-name") ?? "",
                    Need("role"), cmd.Options.GetValueOrDefault("institution"), cmd.Options.GetValueOrDefault("display-role"),
                    cmd.Options.GetValueOrDefault("home")), password, actor, null, ct);
                Console.WriteLine($"created {user.Username} ({user.Role}{(user.InstitutionCode is null ? "" : "/" + user.InstitutionCode)}) id {user.Id}");
                return 0;
            }
            case "reset-password":
            {
                var password = PasswordSource.Read(cmd.Options.GetValueOrDefault(CliArguments.PasswordEnvOption));
                await admin.ResetPasswordAsync(Need("username"), password, cmd.Flags.Contains("must-change"), actor, ct);
                Console.WriteLine("password reset; all sessions revoked; lockout cleared.");
                return 0;
            }
            case "unlock":
                await admin.UnlockAsync(Need("username"), actor, ct); Console.WriteLine("unlocked."); return 0;
            case "disable-user":
                await admin.SetActiveAsync(Need("username"), false, actor, ct); Console.WriteLine("disabled; sessions revoked."); return 0;
            case "enable-user":
                await admin.SetActiveAsync(Need("username"), true, actor, ct); Console.WriteLine("enabled."); return 0;

            case "list-users":
                foreach (var u in await admin.ListUsersAsync(ct))
                    Console.WriteLine($"{u.Username,-18} {u.Role,-10} {u.InstitutionCode ?? "-",-22} {u.Status,-9} " +
                        $"{(u.Locked ? "LOCKED" : "ok"),-7} {(u.NeedsHashUpgrade ? "legacy-hash" : "current-hash"),-12} {(u.MustChangePassword ? "must-change" : ""),-12} {u.Id}");
                return 0;

            case "list-grants":
            case "extend-grants":
                return await Grants(cmd, db, actor, ct);

            case "import-legacy":
                return await ImportLegacy(cmd, admin, actor, ct);

            case "bootstrap-commissioner":
                return await BootstrapCommissioner(cmd, db, admin, permissions, actor, ct);
        }
        throw new CliUsageException("Unhandled command.");
    }

    private static async Task<Guid> ResolveActorAsync(ParsedCommand cmd, AuthDbContext db, CancellationToken ct)
    {
        if (cmd.Options.TryGetValue("actor-id", out var raw))
            return Guid.TryParse(raw, out var g) ? g : throw new CliUsageException("--actor-id must be a GUID.");
        var name = cmd.Options.GetValueOrDefault("username") ?? throw new CliUsageException("Give --username (an account in the auth schema) or --actor-id.");
        var normalized = IdentityService.Normalize(name);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.NormalizedUsername == normalized, ct)
            ?? throw new IdentityAdminException("No such user in the auth schema; use --actor-id instead.");
        return user.Id;
    }

    private static async Task<int> Grants(ParsedCommand cmd, AuthDbContext db, string actor, CancellationToken ct)
    {
        var actorId = await ResolveActorAsync(cmd, db, ct);
        var grants = new GrantAdministration(db.Database.GetConnectionString()!, TimeProvider.System);
        var now = DateTimeOffset.UtcNow;
        if (cmd.Name == "list-grants")
        {
            var rows = await grants.ListAsync(actorId, ct);
            foreach (var g in rows)
                Console.WriteLine($"{g.CaseId}  office {g.OfficeCode,-16} valid until {g.ValidUntil:u}  {(g.Revoked ? "REVOKED" : g.IsActiveAt(now) ? "active" : "EXPIRED")}  grant {g.GrantId}");
            Console.WriteLine($"{rows.Count} case assignment(s) for actor {actorId}.");
            return 0;
        }
        if (!int.TryParse(cmd.Options.GetValueOrDefault("days"), out var days)) throw new CliUsageException("--days is required (1-365).");
        HashSet<Guid>? only = null;
        if (cmd.Options.TryGetValue("cases", out var list))
            only = list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => Guid.TryParse(x, out var id) ? id : throw new CliUsageException("--cases must be comma-separated GUIDs.")).ToHashSet();
        var apply = cmd.Flags.Contains("yes");
        var changes = await grants.ExtendAsync(actorId, days, only, apply, ct);
        foreach (var c in changes)
            Console.WriteLine(c.Skipped != null ? $"skip   {c.Grant.CaseId}: {c.Skipped}"
                : $"{(apply ? "extended" : "would extend")} {c.Grant.CaseId}: {c.Grant.ValidUntil:u} -> {c.NewValidUntil:u}");
        var done = changes.Count(c => c.Skipped == null);
        if (apply && done > 0)
        {
            db.LoginEvents.Add(new StateLandGovernance.Identity.Domain.LoginEvent
            {
                OccurredAt = now, UserId = null, UsernameAttempted = null, EventType = StateLandGovernance.Identity.Domain.LoginEventTypes.GrantsExtended,
                Detail = System.Text.Json.JsonSerializer.Serialize(new { by = actor, actor = actorId, days, cases = done }),
            });
            await db.SaveChangesAsync(ct);
        }
        Console.WriteLine(apply ? $"{done} grant(s) extended." : $"[dry run] {done} grant(s) would be extended by {days} day(s). Re-run with --yes to apply.");
        return 0;
    }

    private static async Task<int> ImportLegacy(ParsedCommand cmd, IdentityAdministration admin, string actor, CancellationToken ct)
    {
        var sourceEnv = cmd.Options.GetValueOrDefault("source-connection-env") ?? "PORTAL_ACCOUNTS_CONNECTION";
        var source = Environment.GetEnvironmentVariable(sourceEnv);
        if (string.IsNullOrWhiteSpace(source)) throw new CliUsageException($"Set {sourceEnv} to the legacy portal accounts connection string.");
        var accounts = await LegacyAccounts.ReadPortalDatabaseAsync(source, ct);
        var accepted = (cmd.Options.GetValueOrDefault("accept-db-id") ?? "ds")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (cmd.Options.TryGetValue("legacy-json", out var jsonPath))
        {
            var mismatches = LegacyAccounts.FindMismatches(accounts, LegacyAccounts.ReadJsonActorIds(jsonPath));
            foreach (var m in mismatches)
                Console.Error.WriteLine($"actor-id mismatch for '{m.Username}': database {m.DatabaseId} vs legacy JSON {m.JsonId}" +
                    (accepted.Contains(m.Username) ? "  -> using the database id (accepted)" : ""));
            var blocking = mismatches.Where(m => !accepted.Contains(m.Username)).ToList();
            if (blocking.Count > 0)
            {
                Console.Error.WriteLine($"stopped: {blocking.Count} unresolved mismatch(es). Nothing was imported. Use --accept-db-id <usernames> only after checking which id your cases and grants use.");
                return 3;
            }
        }
        else Console.Error.WriteLine("warning: --legacy-json not given; actor ids were not compared with the legacy JSON.");

        var dry = cmd.Flags.Contains("dry-run");
        int created = 0, existing = 0;
        foreach (var a in accounts)
        {
            if (string.IsNullOrEmpty(a.PasswordSalt) || string.IsNullOrEmpty(a.PasswordHash))
                throw new IdentityAdminException($"Account '{a.Username}' has no stored password hash; refusing to import.");
            if (await admin.ImportLegacyAsync(a, actor, dry, ct) == ImportOutcome.Created) created++; else existing++;
        }
        Console.WriteLine($"{(dry ? "[dry run] would import" : "imported")} {created} account(s); {existing} already present.");
        return 0;
    }

    private sealed class NoTokenIssuer : IAccessTokenIssuer
    {
        public AccessToken Issue(StateLandGovernance.Identity.Domain.UserAccount user, Guid familyId, DateTimeOffset now, TimeSpan lifetime) =>
            throw new InvalidOperationException("The admin tool never issues tokens.");
    }

    private static async Task<int> BootstrapCommissioner(
        ParsedCommand cmd, AuthDbContext db, IdentityAdministration admin, PermissionService permissions, string actor, CancellationToken ct)
    {
        var email = (cmd.Options.GetValueOrDefault("email") ?? "commissioner@lands.gov.lk").Trim();
        var username = cmd.Options.GetValueOrDefault("username") ?? email;
        var password = PasswordSource.Read(cmd.Options.GetValueOrDefault(CliArguments.PasswordEnvOption));
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == EmailAddressPolicy.Normalize(email), ct))
        {
            Console.WriteLine("commissioner account already exists for that email.");
            return 0;
        }
        var user = await admin.CreateUserAsync(
            new NewUser(null, username, "Land Commissioner", IdentityRoles.Officer, "COMMISSIONER", "Land Commissioner", "/identity/admin", email),
            password,
            actor,
            PlatformPermissions.CommissionerBootstrap.ToList(),
            ct);
        Console.WriteLine($"commissioner ready: {user.Email} id {user.Id}");
        return 0;
    }

    private const string Usage =
        "usage: IdentityAdmin <migrate --yes | create-user --username U --role Applicant|Officer [--institution I] [--display-name N] [--actor-id GUID] [--password-env VAR] |\n" +
        "                      bootstrap-commissioner [--email E] [--username U] [--password-env VAR] |\n" +
        "                      reset-password --username U [--password-env VAR] [--must-change] | unlock --username U | disable-user --username U | enable-user --username U |\n" +
        "                      list-grants (--username U | --actor-id G) | extend-grants (--username U | --actor-id G) --days N [--cases G,G] [--yes] |\n" +
        "                      list-users | import-legacy [--legacy-json PATH] [--accept-db-id ds] [--dry-run]>\n" +
        $"connection: env {ConnectionEnv}. Passwords: env var named by --password-env, or a hidden prompt. Never as an argument.";
}
