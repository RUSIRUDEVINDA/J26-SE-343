using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using StateLandGovernance.GovernanceIntelligence.Application.Commands;
using StateLandGovernance.GovernanceIntelligence.Application.DTOs;
using StateLandGovernance.GovernanceIntelligence.Domain.Services;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Repositories;
using Xunit;

namespace StateLandGovernance.UnitTests.GovernanceIntelligence;

[Trait("Category", "PostgresIntegration")]
[Collection("Component4Postgres")]
public class EarlyGovernanceScreeningPostgresIntegrationTests
{
    private const string PrecedingMigration = "20260825141654_GovernanceIntelligence_RemoveLegacyComplianceChildTables";
    private const string TargetMigration = "20260918072800_GovernanceIntelligence_AddEarlyGovernanceScreeningEvaluations";
    private const string ReferralMigration = "20261008074415_GovernanceIntelligence_AddEarlyGovernanceCommissionerReferrals";
    private const string EnvironmentVariableName = "COMPONENT4_TEST_POSTGRES_CONNECTION";
    private const string ExpectedDatabasePrefix = "component4_screening_test_";

    private static readonly DateTimeOffset SampleUtcTime = new(2026, 9, 18, 12, 0, 0, TimeSpan.Zero);

    private static string GetValidatedTestConnectionString()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvironmentVariableName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Missing test configuration: Environment variable '{EnvironmentVariableName}' is not set. " +
                "To run PostgreSQL integration tests, set this variable to a connection string for a dedicated test database " +
                $"with name prefix '{ExpectedDatabasePrefix}'.");
        }

        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.Database) ||
            !builder.Database.StartsWith(ExpectedDatabasePrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Safety check failed: The configured test database name '{builder.Database}' does not start with the " +
                $"mandatory test prefix '{ExpectedDatabasePrefix}'. Aborting to prevent modifications to working development databases.");
        }

        return connectionString;
    }

    private static GovernanceIntelligenceDbContext CreateDbContext(string connectionString)
    {
        var optionsBuilder = new DbContextOptionsBuilder<GovernanceIntelligenceDbContext>();
        optionsBuilder.UseNpgsql(connectionString, npgsqlOptions =>
        {
            npgsqlOptions.MigrationsAssembly(typeof(GovernanceIntelligenceDbContext).Assembly.GetName().Name);
            npgsqlOptions.MigrationsHistoryTable("__ef_migrations_history", GovernanceIntelligenceDbContext.SchemaName);
        });

        return new GovernanceIntelligenceDbContext(optionsBuilder.Options);
    }

    /// <summary>
    /// A database of this class's own, created from the configured server and dropped afterwards.
    /// The migration-sequence tests below step to a specific migration and assert that a table is
    /// absent beforehand, which only holds when they start from an empty schema. Other PostgreSQL
    /// test classes migrate the shared configured database to the latest version, and several
    /// Component 4 migrations are deliberately forward-only (their Down throws to preserve officer
    /// dispositions), so a shared database can never be stepped back to an earlier migration.
    /// </summary>
    private sealed class IsolatedDatabase : IAsyncDisposable
    {
        private readonly string _adminConnection;
        private readonly string _databaseName;
        public string ConnectionString { get; }

        private IsolatedDatabase(string adminConnection, string databaseName, string connectionString)
        {
            _adminConnection = adminConnection;
            _databaseName = databaseName;
            ConnectionString = connectionString;
        }

        public static async Task<IsolatedDatabase> CreateAsync()
        {
            var builder = new NpgsqlConnectionStringBuilder(GetValidatedTestConnectionString());
            var databaseName = $"{ExpectedDatabasePrefix}seq_{Guid.NewGuid():N}";
            builder.Database = "postgres";
            var adminConnection = builder.ConnectionString;
            builder.Database = databaseName;
            var connectionString = builder.ConnectionString;

            await using (var admin = new NpgsqlConnection(adminConnection))
            {
                await admin.OpenAsync();
                await using var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin);
                await create.ExecuteNonQueryAsync();
            }

            return new IsolatedDatabase(adminConnection, databaseName, connectionString);
        }

        public async ValueTask DisposeAsync()
        {
            // Only ever drops the database this instance created itself (prefix + guid).
            if (!_databaseName.StartsWith(ExpectedDatabasePrefix, StringComparison.Ordinal)) return;
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(_adminConnection);
            await admin.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static EarlyGovernanceScreeningResultDto CreateSampleResult(
        string caseId = "CASE-PG-2026-001",
        string inputVersion = "v1.0")
    {
        return new EarlyGovernanceScreeningResultDto(
            caseId,
            inputVersion,
            "ReviewRequired",
            true,
            [
                new("LegalDispute", "VerifiedPresent", true, false, "EG_LEGAL_DISPUTE_VERIFIED_PRESENT", "Officer review is required.", "DOC-DISPUTE-01", SampleUtcTime),
                new("UnauthorizedOccupation", "Unavailable", false, true, "EG_UNAUTHORIZED_OCCUPATION_UNAVAILABLE", "Evidence is unavailable.", null, null),
                new("UnauthorizedConstruction", "VerifiedAbsent", false, false, "EG_UNAUTHORIZED_CONSTRUCTION_VERIFIED_ABSENT", "No concern recorded.", "DOC-SURVEY-01", SampleUtcTime),
                new("FamilyOrInheritanceClaim", "Unverified", false, true, "EG_FAMILY_OR_INHERITANCE_CLAIM_UNVERIFIED", "Evidence is unverified.", null, null),
                new("MultipleClaimants", "NotApplicable", false, false, "EG_MULTIPLE_CLAIMANTS_NOT_APPLICABLE", "Not applicable.", "DOC-NA-01", SampleUtcTime),
                new("UnresolvedObjection", "Missing", false, true, "EG_UNRESOLVED_OBJECTION_MISSING", "Evidence is missing.", null, null),
                new("PreviousIllegalLandActivity", "VerifiedAbsent", false, false, "EG_PREVIOUS_ILLEGAL_LAND_ACTIVITY_VERIFIED_ABSENT", "No concern recorded.", "DOC-POLICE-01", SampleUtcTime)
            ]);
    }

    [Fact]
    public void SafetyGuard_MissingEnvironmentVariable_ThrowsClearSanitizedMessage()
    {
        var currentVal = Environment.GetEnvironmentVariable(EnvironmentVariableName);
        try
        {
            Environment.SetEnvironmentVariable(EnvironmentVariableName, null);
            var ex = Assert.Throws<InvalidOperationException>(() => GetValidatedTestConnectionString());
            Assert.Contains("Missing test configuration", ex.Message);
            Assert.Contains(EnvironmentVariableName, ex.Message);
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvironmentVariableName, currentVal);
        }
    }

    [Fact]
    public void SafetyGuard_UnsafeDatabaseName_ThrowsSafetyCheckMessage()
    {
        var currentVal = Environment.GetEnvironmentVariable(EnvironmentVariableName);
        try
        {
            Environment.SetEnvironmentVariable(EnvironmentVariableName, "Host=localhost;Database=state_land_governance;Username=test;Password=test");
            var ex = Assert.Throws<InvalidOperationException>(() => GetValidatedTestConnectionString());
            Assert.Contains("Safety check failed", ex.Message);
            Assert.Contains(ExpectedDatabasePrefix, ex.Message);
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvironmentVariableName, currentVal);
        }
    }

    [Fact]
    public async Task RunCompletePostgresIntegrationVerificationAsync()
    {
        await using var isolated = await IsolatedDatabase.CreateAsync();
        var connectionString = isolated.ConnectionString;

        // -------------------------------------------------------------
        // Step 1: Apply migrations through preceding migration & verify table is absent
        // -------------------------------------------------------------
        using (var initialContext = CreateDbContext(connectionString))
        {
            var migrator = initialContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(PrecedingMigration);

            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();

            var tableExistsBefore = await TableExistsAsync(conn, "governance_intelligence", "early_governance_screening_evaluations");
            Assert.False(tableExistsBefore, "Target table must be absent prior to applying the new migration.");
        }

        // -------------------------------------------------------------
        // Step 2: Apply the new early-governance migration & verify presence
        // -------------------------------------------------------------
        using (var migrationContext = CreateDbContext(connectionString))
        {
            var migrator = migrationContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(TargetMigration);

            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();

            var tableExistsAfter = await TableExistsAsync(conn, "governance_intelligence", "early_governance_screening_evaluations");
            Assert.True(tableExistsAfter, "Target table must exist after applying the new migration.");

            var historyExists = await MigrationHistoryEntryExistsAsync(conn, TargetMigration);
            Assert.True(historyExists, $"Migration history entry for '{TargetMigration}' must be present.");
        }

        // -------------------------------------------------------------
        // Step 3: Verify PostgreSQL database schema structure
        // -------------------------------------------------------------
        await using (var conn = new NpgsqlConnection(connectionString))
        {
            await conn.OpenAsync();

            // Columns and types
            var columns = await GetColumnsMetadataAsync(conn, "governance_intelligence", "early_governance_screening_evaluations");

            Assert.Equal("uuid", columns["assessment_id"].DataType);
            Assert.Equal("NO", columns["assessment_id"].IsNullable);

            Assert.Equal("character varying", columns["case_id"].DataType);
            Assert.Equal(100, columns["case_id"].MaxLength);
            Assert.Equal("NO", columns["case_id"].IsNullable);

            Assert.Equal("character varying", columns["input_version"].DataType);
            Assert.Equal(50, columns["input_version"].MaxLength);
            Assert.Equal("NO", columns["input_version"].IsNullable);

            Assert.Equal("timestamp with time zone", columns["created_at_utc"].DataType);
            Assert.Equal("NO", columns["created_at_utc"].IsNullable);

            Assert.Equal("integer", columns["snapshot_schema_version"].DataType);
            Assert.Equal("NO", columns["snapshot_schema_version"].IsNullable);

            Assert.Equal("jsonb", columns["result_snapshot_json"].DataType);
            Assert.Equal("NO", columns["result_snapshot_json"].IsNullable);

            // Primary key
            var pkColumns = await GetPrimaryKeyColumnsAsync(conn, "governance_intelligence", "early_governance_screening_evaluations");
            Assert.Single(pkColumns);
            Assert.Equal("assessment_id", pkColumns[0]);

            // Unique constraints (confirm NO unique constraint on case_id + input_version)
            var uniqueConstraints = await GetUniqueConstraintsAsync(conn, "governance_intelligence", "early_governance_screening_evaluations");
            Assert.Empty(uniqueConstraints);
        }

        // -------------------------------------------------------------
        // Step 4: Storage Scenario A — Save and reload
        // -------------------------------------------------------------
        var assessmentId1 = Guid.NewGuid();
        var sampleResult1 = CreateSampleResult("CASE-PG-001", "v1.0");

        using (var writeContext = CreateDbContext(connectionString))
        {
            // Historical DDL assertions above target the original screening migration.
            // The current repository also maps workflow_run_id, added by the referral
            // migration. Bring this isolated fixture to that dependency before using
            // the current model; do not assert that today's store supports old DDL.
            await writeContext.Database.GetService<IMigrator>().MigrateAsync(ReferralMigration);
            var store = new PostgresEarlyGovernanceScreeningStore(writeContext);
            await store.AddAsync(assessmentId1, SampleUtcTime, sampleResult1);
        }

        using (var readContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(readContext);
            var retrieved = await store.GetByIdAsync(assessmentId1);

            Assert.NotNull(retrieved);
            Assert.Equal(assessmentId1, retrieved.AssessmentId);
            Assert.Equal(SampleUtcTime, retrieved.CreatedAtUtc);
            Assert.Equal(1, retrieved.SnapshotSchemaVersion);

            Assert.Equal(sampleResult1.CaseId, retrieved.Result.CaseId);
            Assert.Equal(sampleResult1.InputVersion, retrieved.Result.InputVersion);
            Assert.Equal(sampleResult1.OverallStatus, retrieved.Result.OverallStatus);
            Assert.Equal(sampleResult1.HasIncompleteEvidence, retrieved.Result.HasIncompleteEvidence);
            Assert.Equal(sampleResult1.IndicatorResults.Count, retrieved.Result.IndicatorResults.Count);

            for (int i = 0; i < sampleResult1.IndicatorResults.Count; i++)
            {
                var expected = sampleResult1.IndicatorResults[i];
                var actual = retrieved.Result.IndicatorResults[i];

                Assert.Equal(expected.IndicatorType, actual.IndicatorType);
                Assert.Equal(expected.EvidenceState, actual.EvidenceState);
                Assert.Equal(expected.RequiresReview, actual.RequiresReview);
                Assert.Equal(expected.NeedsEvidence, actual.NeedsEvidence);
                Assert.Equal(expected.ReasonCode, actual.ReasonCode);
                Assert.Equal(expected.Message, actual.Message);
                Assert.Equal(expected.EvidenceReference, actual.EvidenceReference);
                Assert.Equal(expected.RecordedAtUtc, actual.RecordedAtUtc);
            }
        }

        // -------------------------------------------------------------
        // Step 5: Storage Scenario B — Multiple assessments for same CaseId and InputVersion
        // -------------------------------------------------------------
        var assessmentId2 = Guid.NewGuid();
        var sampleUtcTime2 = SampleUtcTime.AddHours(3);

        using (var writeContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(writeContext);
            await store.AddAsync(assessmentId2, sampleUtcTime2, sampleResult1);
        }

        using (var readContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(readContext);

            var read1 = await store.GetByIdAsync(assessmentId1);
            var read2 = await store.GetByIdAsync(assessmentId2);

            Assert.NotNull(read1);
            Assert.NotNull(read2);
            Assert.Equal(assessmentId1, read1.AssessmentId);
            Assert.Equal(assessmentId2, read2.AssessmentId);
            Assert.Equal(SampleUtcTime, read1.CreatedAtUtc);
            Assert.Equal(sampleUtcTime2, read2.CreatedAtUtc);
            Assert.Equal(sampleResult1.CaseId, read1.Result.CaseId);
            Assert.Equal(sampleResult1.CaseId, read2.Result.CaseId);
        }

        // -------------------------------------------------------------
        // Step 6: Storage Scenario C — Duplicate assessment ID triggers 23505 unique violation
        // -------------------------------------------------------------
        using (var failContext = CreateDbContext(connectionString))
        {
            var failStore = new PostgresEarlyGovernanceScreeningStore(failContext);

            var dbEx = await Assert.ThrowsAsync<DbUpdateException>(async () =>
            {
                await failStore.AddAsync(assessmentId1, SampleUtcTime.AddDays(1), sampleResult1);
            });

            var postgresEx = Assert.IsType<PostgresException>(dbEx.InnerException);
            Assert.Equal("23505", postgresEx.SqlState);
        }

        using (var verifyContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(verifyContext);
            var original = await store.GetByIdAsync(assessmentId1);

            Assert.NotNull(original);
            Assert.Equal(SampleUtcTime, original.CreatedAtUtc);
        }

        // -------------------------------------------------------------
        // Step 7: Storage Scenario D — Unknown ID returns null
        // -------------------------------------------------------------
        using (var readContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(readContext);
            var result = await store.GetByIdAsync(Guid.NewGuid());
            Assert.Null(result);
        }

        // -------------------------------------------------------------
        // Step 8: Storage Scenario E — Cancellation propagation
        // -------------------------------------------------------------
        var cancelledAssessmentId = Guid.NewGuid();
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();

            using var cancelContext = CreateDbContext(connectionString);
            var store = new PostgresEarlyGovernanceScreeningStore(cancelContext);

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                store.AddAsync(cancelledAssessmentId, SampleUtcTime, sampleResult1, cts.Token));
        }

        using (var verifyContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(verifyContext);
            var retrieved = await store.GetByIdAsync(cancelledAssessmentId);
            Assert.Null(retrieved);
        }

        // -------------------------------------------------------------
        // Step 9: Storage Scenario F — Structurally incomplete snapshot via raw SQL
        // -------------------------------------------------------------
        var incompleteAssessmentId = Guid.NewGuid();
        const string secretMarker = "CONFIDENTIAL_INCOMPLETE_MARKER_987654";
        var incompleteJson = $$"""
        {
            "caseId": "CASE-INCOMPLETE-PG",
            "inputVersion": "v1.0",
            "hasIncompleteEvidence": false,
            "secretPayload": "{{secretMarker}}",
            "indicatorResults": []
        }
        """; // overallStatus is deliberately omitted

        await using (var conn = new NpgsqlConnection(connectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO governance_intelligence.early_governance_screening_evaluations
                (assessment_id, case_id, input_version, created_at_utc, snapshot_schema_version, result_snapshot_json)
                VALUES (@id, @caseId, @inputVersion, @createdAt, @schemaVersion, @json::jsonb);
            """;
            cmd.Parameters.AddWithValue("id", incompleteAssessmentId);
            cmd.Parameters.AddWithValue("caseId", "CASE-INCOMPLETE-PG");
            cmd.Parameters.AddWithValue("inputVersion", "v1.0");
            cmd.Parameters.AddWithValue("createdAt", SampleUtcTime);
            cmd.Parameters.AddWithValue("schemaVersion", 1);
            cmd.Parameters.AddWithValue("json", incompleteJson);
            await cmd.ExecuteNonQueryAsync();
        }

        using (var readContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(readContext);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.GetByIdAsync(incompleteAssessmentId));

            Assert.Contains("overallStatus", ex.Message);
            Assert.DoesNotContain(secretMarker, ex.Message);
            Assert.DoesNotContain(secretMarker, ex.ToString());
        }
    }

    [Fact]
    public async Task ReferralIntent_MigrationsAtomicPersistenceHistoryAndRetryState_AreVerifiedOnPostgres()
    {
        await using var isolated = await IsolatedDatabase.CreateAsync();
        var connectionString = isolated.ConnectionString;
        using (var migrationContext = CreateDbContext(connectionString))
        {
            await migrationContext.Database.MigrateAsync();
        }

        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            Assert.True(await MigrationHistoryEntryExistsAsync(connection, ReferralMigration));
            Assert.True(await TableExistsAsync(connection, "governance_intelligence", "early_governance_referrals"));
        }

        var assessmentId = Guid.NewGuid();
        var workflowRunId = Guid.NewGuid();
        var referralId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        const string caseId = "CASE-PG-REFERRAL-001";
        var result = CreateSampleResult(caseId, "v-referral-1");
        var intent = new EarlyGovernanceReferralIntentDto(
            referralId, correlationId, assessmentId, caseId, workflowRunId,
            "EG_COMMISSIONER_REFERRAL_REQUIRED", "Approved referral rule matched fictional evidence.",
            ["DOC-FICTIONAL-001", "DOC-FICTIONAL-002"], SampleUtcTime);

        using (var writeContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(writeContext);
            await store.AddAssessmentAsync(
                assessmentId, workflowRunId, SampleUtcTime, result, intent);
        }

        using (var freshContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(freshContext);
            var stored = await store.GetByIdAsync(assessmentId);
            Assert.NotNull(stored);
            Assert.Equal(workflowRunId, stored.WorkflowRunId);
            Assert.Equal(caseId, stored.Result.CaseId);
            var referral = Assert.IsType<StoredEarlyGovernanceReferralDto>(stored.Referral);
            Assert.Equal(referralId, referral.ReferralId);
            Assert.Equal(correlationId, referral.CorrelationId);
            Assert.Equal(assessmentId, referral.AssessmentId);
            Assert.Equal(workflowRunId, referral.WorkflowRunId);
            Assert.Equal(intent.ReasonCode, referral.ReasonCode);
            Assert.Equal(intent.Reason, referral.Reason);
            Assert.Equal(intent.EvidenceReferences, referral.EvidenceReferences);
            Assert.Equal(SampleUtcTime, referral.RequestedAtUtc);
            Assert.Equal(EarlyGovernanceReferralDeliveryState.Pending, referral.DeliveryState);
            Assert.Equal(0, referral.DeliveryAttemptCount);
        }

        var secondAssessmentId = Guid.NewGuid();
        var secondIntent = intent with
        {
            ReferralId = Guid.NewGuid(),
            AssessmentId = secondAssessmentId,
            RequestedAtUtc = SampleUtcTime.AddMinutes(1)
        };
        using (var duplicateContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(duplicateContext);
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => store.AddAssessmentAsync(
                secondAssessmentId, workflowRunId, SampleUtcTime.AddMinutes(1), result, secondIntent));
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
        }
        using (var rollbackContext = CreateDbContext(connectionString))
        {
            Assert.Null(await new PostgresEarlyGovernanceScreeningStore(rollbackContext).GetByIdAsync(secondAssessmentId));
        }

        var thirdAssessmentId = Guid.NewGuid();
        var thirdIntent = intent with
        {
            ReferralId = Guid.NewGuid(), CorrelationId = Guid.NewGuid(), AssessmentId = thirdAssessmentId,
            RequestedAtUtc = SampleUtcTime.AddMinutes(2)
        };
        using (var historyWriteContext = CreateDbContext(connectionString))
        {
            await new PostgresEarlyGovernanceScreeningStore(historyWriteContext).AddAssessmentAsync(
                thirdAssessmentId, workflowRunId, SampleUtcTime.AddMinutes(2), result, thirdIntent);
        }
        using (var historyContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(historyContext);
            var limited = await store.GetReferralHistoryByCaseIdAsync(caseId, 1);
            Assert.Single(limited);
            Assert.Equal(thirdIntent.ReferralId, limited[0].ReferralId);
            Assert.Empty(await store.GetReferralHistoryByCaseIdAsync("CASE-PG-OTHER", 10));
        }

        using (var deliveryContext = CreateDbContext(connectionString))
        {
            var store = new PostgresEarlyGovernanceScreeningStore(deliveryContext);
            Assert.True(await store.TryBeginReferralDeliveryAsync(referralId, 0, SampleUtcTime.AddMinutes(3)));
            Assert.False(await store.TryBeginReferralDeliveryAsync(referralId, 1, SampleUtcTime.AddMinutes(4)));
            await store.MarkReferralDeliveryFailedAsync(referralId, 1, "C3_TEMPORARILY_UNAVAILABLE");
            Assert.True(await store.TryBeginReferralDeliveryAsync(referralId, 1, SampleUtcTime.AddMinutes(4)));
            await store.MarkReferralAcknowledgedAsync(
                referralId, 2, SampleUtcTime.AddMinutes(5), "COMMISSIONER-REVIEW-PG-001");
            Assert.False(await store.TryBeginReferralDeliveryAsync(referralId, 2, SampleUtcTime.AddMinutes(6)));
        }
        using (var deliveryReadContext = CreateDbContext(connectionString))
        {
            var referral = await new PostgresEarlyGovernanceScreeningStore(deliveryReadContext)
                .GetReferralByIdAsync(referralId);
            Assert.NotNull(referral);
            Assert.Equal(EarlyGovernanceReferralDeliveryState.Acknowledged, referral.DeliveryState);
            Assert.Equal(2, referral.DeliveryAttemptCount);
            Assert.Equal("COMMISSIONER-REVIEW-PG-001", referral.CommissionerReviewProcessReference);
            Assert.Null(referral.LastFailureCode);
        }

        await using var constraintConnection = new NpgsqlConnection(connectionString);
        await constraintConnection.OpenAsync();
        await using var invalidCommand = constraintConnection.CreateCommand();
        invalidCommand.CommandText = """
            UPDATE governance_intelligence.early_governance_referrals
            SET delivery_attempt_count = -1
            WHERE referral_id = @referralId;
        """;
        invalidCommand.Parameters.AddWithValue("referralId", referralId);
        var constraintException = await Assert.ThrowsAsync<PostgresException>(() => invalidCommand.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, constraintException.SqlState);
    }

    private static async Task<bool> TableExistsAsync(NpgsqlConnection conn, string schema, string table)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM information_schema.tables
                WHERE table_schema = @schema AND table_name = @table
            );
        """;
        cmd.Parameters.AddWithValue("schema", schema);
        cmd.Parameters.AddWithValue("table", table);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<bool> MigrationHistoryEntryExistsAsync(NpgsqlConnection conn, string migrationId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM governance_intelligence.__ef_migrations_history
                WHERE "MigrationId" = @migrationId
            );
        """;
        cmd.Parameters.AddWithValue("migrationId", migrationId);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private record ColumnMetadata(string DataType, int? MaxLength, string IsNullable);

    private static async Task<Dictionary<string, ColumnMetadata>> GetColumnsMetadataAsync(
        NpgsqlConnection conn, string schema, string table)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT column_name, data_type, character_maximum_length, is_nullable
            FROM information_schema.columns
            WHERE table_schema = @schema AND table_name = @table;
        """;
        cmd.Parameters.AddWithValue("schema", schema);
        cmd.Parameters.AddWithValue("table", table);

        var result = new Dictionary<string, ColumnMetadata>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var colName = reader.GetString(0);
            var dataType = reader.GetString(1);
            var maxLen = reader.IsDBNull(2) ? (int?)null : reader.GetInt32(2);
            var isNullable = reader.GetString(3);
            result[colName] = new ColumnMetadata(dataType, maxLen, isNullable);
        }

        return result;
    }

    private static async Task<List<string>> GetPrimaryKeyColumnsAsync(
        NpgsqlConnection conn, string schema, string table)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT kcu.column_name
            FROM information_schema.table_constraints tc
            JOIN information_schema.key_column_usage kcu
              ON tc.constraint_name = kcu.constraint_name
              AND tc.table_schema = kcu.table_schema
            WHERE tc.table_schema = @schema
              AND tc.table_name = @table
              AND tc.constraint_type = 'PRIMARY KEY'
            ORDER BY kcu.ordinal_position;
        """;
        cmd.Parameters.AddWithValue("schema", schema);
        cmd.Parameters.AddWithValue("table", table);

        var columns = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    private static async Task<List<string>> GetUniqueConstraintsAsync(
        NpgsqlConnection conn, string schema, string table)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT tc.constraint_name
            FROM information_schema.table_constraints tc
            WHERE tc.table_schema = @schema
              AND tc.table_name = @table
              AND tc.constraint_type = 'UNIQUE';
        """;
        cmd.Parameters.AddWithValue("schema", schema);
        cmd.Parameters.AddWithValue("table", table);

        var constraints = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            constraints.Add(reader.GetString(0));
        }

        return constraints;
    }
}
