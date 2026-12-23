using IdentityAdmin;

namespace StateLandGovernance.UnitTests.Identity;

public sealed class CliTests
{
    [Theory]
    [InlineData("create-user", "--username", "x", "--role", "Officer", "--password", "Sup3rSecretValue!")]
    [InlineData("create-user", "--username", "x", "--role", "Officer", "--password=Sup3rSecretValue!")]
    [InlineData("create-user", "--username", "x", "--role", "Officer", "--pwd", "abc")]
    [InlineData("create-user", "--username", "x", "--role", "Officer", "-p", "abc")]
    [InlineData("reset-password", "--username", "x", "--new-password", "abc")]
    [InlineData("reset-password", "--username", "x", "hunter2hunter2")]
    [InlineData("reset-password", "--username", "x", "--token", "abc")]
    public void AnyPasswordLikeArgument_IsRefused_AndNeverEchoed(params string[] args)
    {
        var e = Assert.Throws<CliUsageException>(() => CliArguments.Parse(args));
        Assert.DoesNotContain("Sup3rSecretValue", e.Message);
        Assert.DoesNotContain("hunter2hunter2", e.Message);
    }

    [Fact]
    public void PasswordEnvOption_IsAccepted_AndOnlyHoldsTheVariableName()
    {
        var cmd = CliArguments.Parse(["create-user", "--username", "ds1", "--role", "Officer", "--institution", "DS", "--password-env", "MY_PW"]);
        Assert.Equal("MY_PW", cmd.Options["password-env"]);
        Assert.DoesNotContain(cmd.Options.Keys, k => k == "password");
    }

    [Fact] public void UnknownCommandOrOption_IsRefused()
    {
        Assert.Throws<CliUsageException>(() => CliArguments.Parse(["drop-database"]));
        Assert.Throws<CliUsageException>(() => CliArguments.Parse(["list-users", "--username", "x"]));
        Assert.Throws<CliUsageException>(() => CliArguments.Parse([]));
    }

    [Fact] public void NoCommandDeclaresAPasswordValueOption()
    {
        foreach (var name in CliArguments.CommandNames)
            foreach (var probe in new[] { "--password", "--pass", "--pw", "--secret" })
                Assert.Throws<CliUsageException>(() => CliArguments.Parse([name, probe, "value"]));
    }

    [Fact] public void PasswordSource_ReadsFromEnvironmentVariable()
    {
        Assert.Equal("from-env-value", PasswordSource.Read("MY_PW", n => n == "MY_PW" ? "from-env-value" : null));
        Assert.Throws<CliUsageException>(() => PasswordSource.Read("MY_PW", _ => null));
    }

    [Fact] public void PasswordSource_WithoutTerminalOrEnv_FailsInsteadOfReadingStdinArgs() =>
        Assert.Throws<CliUsageException>(() => PasswordSource.Read(null, _ => null, new FakePrompt(false, [])));

    [Fact] public void PasswordSource_PromptRequiresMatchingConfirmation()
    {
        Assert.Equal("typed-secret-1", PasswordSource.Read(null, _ => null, new FakePrompt(true, ["typed-secret-1", "typed-secret-1"])));
        Assert.Throws<CliUsageException>(() => PasswordSource.Read(null, _ => null, new FakePrompt(true, ["a", "b"])));
    }

    [Fact] public void LegacyMismatch_IsDetected()
    {
        var id = Guid.NewGuid();
        var accounts = new[] { LegacyAccounts.Parse(id, "ds", "{\"TokenRole\":\"Officer\",\"Institution\":\"DS\",\"PasswordSalt\":\"AAAA\",\"PasswordHash\":\"BBBB\"}") };
        var json = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase) { ["DS"] = Guid.NewGuid() };
        var mismatch = Assert.Single(LegacyAccounts.FindMismatches(accounts, json));
        Assert.Equal(id, mismatch.DatabaseId);
        Assert.Empty(LegacyAccounts.FindMismatches(accounts, new Dictionary<string, Guid> { ["ds"] = id }));
    }

    private sealed class FakePrompt(bool interactive, string[] answers) : IPasswordPrompt
    {
        private int next;
        public bool IsInteractive => interactive;
        public string Ask(string label) => answers[next++];
    }
}
