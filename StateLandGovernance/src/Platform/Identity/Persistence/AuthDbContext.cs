using Microsoft.EntityFrameworkCore;
using MongoDB.EntityFrameworkCore.Extensions;
using StateLandGovernance.Identity.Domain;

namespace StateLandGovernance.Identity.Persistence;

/// <summary>Identity store: schema "auth" with its own migrations history table in that schema.</summary>
public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options)
{
    public static bool UseMongoStore { get; set; }

    public const string Schema = "auth";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public DbSet<UserAccount> Users => Set<UserAccount>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<LoginEvent> LoginEvents => Set<LoginEvent>();
    public DbSet<ExternalIdentity> ExternalIdentities => Set<ExternalIdentity>();
    public DbSet<UserPermission> UserPermissions => Set<UserPermission>();
    public DbSet<EmailVerificationToken> EmailVerificationTokens => Set<EmailVerificationToken>();

    public static void ConfigureNpgsql(Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.NpgsqlDbContextOptionsBuilder npgsql) =>
        npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Schema);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (UseMongoStore)
        {
            ConfigureMongo(modelBuilder);
            return;
        }

        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<UserAccount>(b =>
        {
            b.ToTable("users");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Username).HasMaxLength(100).IsRequired();
            b.Property(x => x.NormalizedUsername).HasMaxLength(100).IsRequired();
            b.Property(x => x.Email).HasMaxLength(256).IsRequired();
            b.Property(x => x.NormalizedEmail).HasMaxLength(256).IsRequired();
            b.HasIndex(x => x.NormalizedUsername).IsUnique();
            b.HasIndex(x => x.NormalizedEmail).IsUnique();
            b.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            b.Property(x => x.DisplayRole).HasMaxLength(100);
            b.Property(x => x.Role).HasMaxLength(50).IsRequired();
            b.Property(x => x.InstitutionCode).HasMaxLength(100);
            b.Property(x => x.HomePath).HasMaxLength(200);
            b.Property(x => x.Status).HasMaxLength(20).IsRequired();
            b.Property(x => x.PasswordHash).HasMaxLength(300).IsRequired();
            b.Property(x => x.CreatedBy).HasMaxLength(200).IsRequired();
            b.ToTable(t =>
            {
                t.HasCheckConstraint("ck_users_role", "role IN ('Applicant','Officer')");
                t.HasCheckConstraint("ck_users_status", "status IN ('active','disabled')");
            });
        });

        modelBuilder.Entity<RefreshToken>(b =>
        {
            b.ToTable("refresh_tokens");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.TokenHash).IsRequired();
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => x.UserId);
            b.HasIndex(x => x.FamilyId);
            b.Property(x => x.RevokedReason).HasMaxLength(100);
            b.Property(x => x.Ip).HasMaxLength(64);
            b.Property(x => x.UserAgent).HasMaxLength(400);
            b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LoginEvent>(b =>
        {
            b.ToTable("login_events");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedOnAdd();
            b.Property(x => x.UsernameAttempted).HasMaxLength(100);
            b.Property(x => x.EventType).HasMaxLength(60).IsRequired();
            b.Property(x => x.Ip).HasMaxLength(64);
            b.Property(x => x.UserAgent).HasMaxLength(400);
            b.Property(x => x.CorrelationId).HasMaxLength(100);
            b.Property(x => x.Detail).HasColumnType("jsonb");
            b.HasIndex(x => new { x.UserId, x.OccurredAt });
            b.HasIndex(x => x.OccurredAt);
        });

        modelBuilder.Entity<ExternalIdentity>(b =>
        {
            b.ToTable("user_external_identities");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Provider).HasMaxLength(100).IsRequired();
            b.Property(x => x.Subject).HasMaxLength(300).IsRequired();
            b.HasIndex(x => new { x.Provider, x.Subject }).IsUnique();
            b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<UserPermission>(b =>
        {
            b.ToTable("user_permissions");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Permission).HasMaxLength(100).IsRequired();
            b.Property(x => x.GrantedBy).HasMaxLength(200).IsRequired();
            b.Property(x => x.RevokedBy).HasMaxLength(200);
            b.HasIndex(x => x.UserId);
            b.HasIndex(x => new { x.UserId, x.Permission })
                .IsUnique()
                .HasFilter("revoked_at IS NULL");
            b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EmailVerificationToken>(b =>
        {
            b.ToTable("email_verification_tokens");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.TokenHash).IsRequired();
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => x.UserId);
            b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        // snake_case columns, consistent with the rest of the platform
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties())
                property.SetColumnName(ToSnake(property.Name));
    }

    private static void ConfigureMongo(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserAccount>(b =>
        {
            b.ToCollection("users");
            b.HasKey(x => x.Id);
        });
        modelBuilder.Entity<RefreshToken>(b =>
        {
            b.ToCollection("refresh_tokens");
            b.HasKey(x => x.Id);
            b.HasIndex(x => x.TokenHash).IsUnique();
        });
        modelBuilder.Entity<LoginEvent>(b =>
        {
            b.ToCollection("login_events");
            b.HasKey(x => x.Id);
        });
        modelBuilder.Entity<ExternalIdentity>(b =>
        {
            b.ToCollection("user_external_identities");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.Provider, x.Subject }).IsUnique();
        });
        modelBuilder.Entity<UserPermission>(b =>
        {
            b.ToCollection("user_permissions");
            b.HasKey(x => x.Id);
        });
        modelBuilder.Entity<EmailVerificationToken>(b =>
        {
            b.ToCollection("email_verification_tokens");
            b.HasKey(x => x.Id);
            b.HasIndex(x => x.TokenHash).IsUnique();
        });
    }

    /// <summary>Application-level append-only guard; the database trigger in the migration is the second layer.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void GuardAppendOnly()
    {
        if (ChangeTracker.Entries<LoginEvent>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("login_events is append-only: rows cannot be updated or deleted.");
    }

    private static string ToSnake(string name)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && !char.IsUpper(name[i - 1])) sb.Append('_');
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}

public sealed class AuthDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<AuthDbContext>
{
    /// <summary>Design time only. Never connects when generating a migration; no credentials are embedded.</summary>
    public AuthDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("IDENTITY_DESIGN_CONNECTION")
            ?? "Host=localhost;Database=identity_design_only";
        return new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>()
            .UseNpgsql(connection, AuthDbContext.ConfigureNpgsql).Options);
    }
}
