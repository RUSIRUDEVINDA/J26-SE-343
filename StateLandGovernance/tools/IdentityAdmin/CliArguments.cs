namespace IdentityAdmin;

public sealed record ParsedCommand(string Name, IReadOnlyDictionary<string, string> Options, IReadOnlySet<string> Flags);

/// <summary>
/// Strict parser. A password can never be supplied as an argument: any option that looks like a password,
/// secret or token is refused, and so is any option not on the command's allow-list.
/// </summary>
public static class CliArguments
{
    public const string PasswordEnvOption = "password-env";

    private static readonly Dictionary<string, (string[] Values, string[] Flags)> Commands = new()
    {
        ["migrate"] = ([], ["yes"]),
        ["create-user"] = (["username", "role", "institution", "display-name", "display-role", "actor-id", "home", PasswordEnvOption], []),
        ["reset-password"] = (["username", PasswordEnvOption], ["must-change"]),
        ["unlock"] = (["username"], []),
        ["disable-user"] = (["username"], []),
        ["enable-user"] = (["username"], []),
        ["list-users"] = ([], []),
        ["list-grants"] = (["username", "actor-id"], []),
        ["extend-grants"] = (["username", "actor-id", "days", "cases"], ["yes"]),
        ["import-legacy"] = (["legacy-json", "accept-db-id", "source-connection-env"], ["dry-run"]),
        ["bootstrap-commissioner"] = (["email", "username", PasswordEnvOption], []),
    };

    public static IReadOnlyCollection<string> CommandNames => Commands.Keys;

    /// <exception cref="CliUsageException">for any unknown, malformed or password-like argument.</exception>
    public static ParsedCommand Parse(string[] args)
    {
        if (args.Length == 0) throw new CliUsageException("No command given.");
        var name = args[0];
        if (!Commands.TryGetValue(name, out var spec)) throw new CliUsageException($"Unknown command '{name}'.");
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var flags = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 1; i < args.Length; i++)
        {
            var raw = args[i];
            if (!raw.StartsWith("--", StringComparison.Ordinal))
            {
                if (LooksSecret(raw)) throw new CliUsageException("Passwords must not be given as arguments. Use --password-env or the prompt.");
                throw new CliUsageException($"Unexpected argument '{Redact(raw)}'.");
            }
            var key = raw[2..];
            string? inline = null;
            var eq = key.IndexOf('=');
            if (eq >= 0) { inline = key[(eq + 1)..]; key = key[..eq]; }
            if (LooksSecret(key) && key != PasswordEnvOption)
                throw new CliUsageException("Passwords must not be given as arguments. Use --password-env or the prompt.");
            if (spec.Flags.Contains(key)) { flags.Add(key); continue; }
            if (!spec.Values.Contains(key)) throw new CliUsageException($"Option '--{key}' is not valid for '{name}'.");
            if (inline == null)
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new CliUsageException($"Option '--{key}' needs a value.");
                inline = args[++i];
            }
            options[key] = inline;
        }
        return new ParsedCommand(name, options, flags);
    }

    private static bool LooksSecret(string text)
    {
        var t = text.ToLowerInvariant().TrimStart('-');
        return t.Contains("pass") || t.Contains("pwd") || t == "pw" || t == "p" || t.Contains("secret") || t.Contains("token");
    }

    private static string Redact(string value) => value.Length <= 2 ? "***" : value[..2] + "***";
}

public sealed class CliUsageException(string message) : Exception(message);
