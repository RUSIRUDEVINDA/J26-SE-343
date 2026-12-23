namespace StateLandGovernance.Identity.Security;

/// <summary>5 consecutive failures lock the account for 15 minutes; each repeat lockout doubles it (capped at 24 h).</summary>
public static class LockoutPolicy
{
    public const int Threshold = 5;
    public static readonly TimeSpan BaseDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(24);

    /// <param name="lockoutLevel">Number of lockouts already served since the last successful sign-in (0 for the first).</param>
    public static TimeSpan DurationFor(int lockoutLevel)
    {
        var level = Math.Clamp(lockoutLevel, 0, 20);
        var ticks = BaseDuration.Ticks * (1L << level);
        return TimeSpan.FromTicks(Math.Min(ticks, MaxDuration.Ticks));
    }
}
