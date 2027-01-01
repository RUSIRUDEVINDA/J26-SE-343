namespace IdentityAdmin;

/// <summary>Reads a password from the named environment variable or from a hidden, confirmed prompt. Never from arguments.</summary>
public static class PasswordSource
{
    public static string Read(string? envVarName, Func<string, string?>? getEnv = null, IPasswordPrompt? prompt = null)
    {
        getEnv ??= Environment.GetEnvironmentVariable;
        if (!string.IsNullOrWhiteSpace(envVarName))
        {
            var value = getEnv(envVarName);
            if (string.IsNullOrEmpty(value)) throw new CliUsageException($"Environment variable '{envVarName}' is not set or is empty.");
            return value;
        }
        prompt ??= new ConsolePasswordPrompt();
        if (!prompt.IsInteractive)
            throw new CliUsageException("No terminal available for a hidden prompt. Set the password in an environment variable and pass --password-env NAME.");
        var first = prompt.Ask("Password: ");
        var second = prompt.Ask("Repeat password: ");
        if (!string.Equals(first, second, StringComparison.Ordinal)) throw new CliUsageException("The two passwords do not match.");
        return first;
    }
}

public interface IPasswordPrompt
{
    bool IsInteractive { get; }
    string Ask(string label);
}

public sealed class ConsolePasswordPrompt : IPasswordPrompt
{
    public bool IsInteractive => !Console.IsInputRedirected;

    public string Ask(string label)
    {
        Console.Error.Write(label);
        var buffer = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) { Console.Error.WriteLine(); break; }
            if (key.Key == ConsoleKey.Backspace) { if (buffer.Length > 0) buffer.Length--; continue; }
            if (!char.IsControl(key.KeyChar)) buffer.Append(key.KeyChar);
        }
        return buffer.ToString();
    }
}
