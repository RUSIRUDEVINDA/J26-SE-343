namespace StateLandGovernance.Identity.Persistence;

/// <summary>MongoDB EF has no bigint identity sequence; Postgres uses the database default on insert.</summary>
internal static class LoginEventIds
{
    internal static long New() => AuthDbContext.UseMongoStore ? DateTime.UtcNow.Ticks : 0;
}