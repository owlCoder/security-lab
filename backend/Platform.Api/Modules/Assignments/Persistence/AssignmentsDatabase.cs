using Npgsql;

namespace Platform.Api.Modules.Assignments.Persistence;

/// <summary>Versioned PostgreSQL schema and local demonstration data for ASN-04 and ASN-06.</summary>
public static class AssignmentsDatabase
{
    public const string ConnectionStringName = "Assignments";
    public const string Schema = "assignments";
    public static readonly Guid DevelopmentAssignmentId = Guid.Parse("a5500000-0000-4000-8000-000000000015");
    public const string DevelopmentCourseId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";

    private const long MigrationLockKey = 4_150_415;

    internal static readonly IReadOnlyList<(int Version, string Sql)> Migrations =
    [
        (1, """
            CREATE TABLE assignments.assignments (
                id uuid PRIMARY KEY,
                course_id varchar(64) NOT NULL,
                group_id varchar(64) NULL,
                scope smallint NOT NULL,
                published_lab_revision_id varchar(128) NOT NULL,
                available_from_utc timestamptz NULL,
                due_at_utc timestamptz NOT NULL,
                max_attempts integer NOT NULL,
                allow_start_after_deadline boolean NOT NULL DEFAULT false,
                status smallint NOT NULL,
                CONSTRAINT ck_assignments_max_attempts CHECK (max_attempts >= 1),
                CONSTRAINT ck_assignments_status CHECK (status IN (1, 2)),
                CONSTRAINT ck_assignments_scope CHECK (scope IN (1, 2)),
                CONSTRAINT ck_assignments_scope_group CHECK (
                    (scope = 1 AND group_id IS NULL) OR (scope = 2 AND group_id IS NOT NULL)),
                CONSTRAINT ck_assignments_window CHECK (available_from_utc IS NULL OR available_from_utc <= due_at_utc)
            );
            CREATE INDEX ix_assignments_course ON assignments.assignments (course_id);

            CREATE TABLE assignments.attempt_counters (
                assignment_id uuid NOT NULL REFERENCES assignments.assignments (id),
                student_id varchar(64) NOT NULL,
                attempts_used integer NOT NULL,
                PRIMARY KEY (assignment_id, student_id),
                CONSTRAINT ck_attempt_counters_used CHECK (attempts_used >= 0)
            );
            CREATE TABLE assignments.attempts (
                id uuid PRIMARY KEY,
                assignment_id uuid NOT NULL REFERENCES assignments.assignments (id),
                student_id varchar(64) NOT NULL,
                request_id uuid NOT NULL,
                attempt_number integer NOT NULL,
                published_lab_revision_id varchar(128) NOT NULL,
                started_at_utc timestamptz NOT NULL,
                CONSTRAINT ck_attempts_number CHECK (attempt_number >= 1),
                CONSTRAINT ux_attempts_request UNIQUE (assignment_id, student_id, request_id),
                CONSTRAINT ux_attempts_number UNIQUE (assignment_id, student_id, attempt_number)
            );
            CREATE TABLE assignments.deadline_overrides (
                assignment_id uuid NOT NULL REFERENCES assignments.assignments (id),
                student_id varchar(64) NOT NULL,
                version integer NOT NULL,
                due_at_utc timestamptz NOT NULL,
                previous_due_at_utc timestamptz NOT NULL,
                extended_by_id varchar(64) NOT NULL,
                extended_at_utc timestamptz NOT NULL,
                PRIMARY KEY (assignment_id, student_id, version),
                CONSTRAINT ck_deadline_overrides_version CHECK (version >= 1),
                CONSTRAINT ck_deadline_overrides_later CHECK (due_at_utc > previous_due_at_utc)
            );
            """),
        (2, """
            -- Databases created by the earlier ASN storage branch had version 1 without ASN-05 scope fields.
            -- Keep existing course assignments valid while making the schema compatible with the current model.
            ALTER TABLE assignments.assignments
                ADD COLUMN IF NOT EXISTS group_id varchar(64) NULL;
            ALTER TABLE assignments.assignments
                ADD COLUMN IF NOT EXISTS scope smallint NOT NULL DEFAULT 1;

            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint
                    WHERE conname = 'ck_assignments_scope' AND connamespace = 'assignments'::regnamespace)
                THEN
                    ALTER TABLE assignments.assignments
                        ADD CONSTRAINT ck_assignments_scope CHECK (scope IN (1, 2));
                END IF;

                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint
                    WHERE conname = 'ck_assignments_scope_group' AND connamespace = 'assignments'::regnamespace)
                THEN
                    ALTER TABLE assignments.assignments
                        ADD CONSTRAINT ck_assignments_scope_group CHECK (
                            (scope = 1 AND group_id IS NULL) OR (scope = 2 AND group_id IS NOT NULL));
                END IF;
            END $$;
            """),
    ];

    public static int LatestVersion => Migrations.Max(migration => migration.Version);

    public static async Task MigrateAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(connection, transaction, $"SELECT pg_advisory_xact_lock({MigrationLockKey});", cancellationToken);
        await ExecuteAsync(connection, transaction, """
            CREATE SCHEMA IF NOT EXISTS assignments;
            CREATE TABLE IF NOT EXISTS assignments.schema_versions (
                version integer PRIMARY KEY,
                applied_at_utc timestamptz NOT NULL DEFAULT now());
            """, cancellationToken);

        var applied = new HashSet<int>();
        await using (var command = new NpgsqlCommand("SELECT version FROM assignments.schema_versions;", connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) applied.Add(reader.GetInt32(0));

        foreach (var (version, sql) in Migrations.Where(migration => !applied.Contains(migration.Version)))
        {
            await ExecuteAsync(connection, transaction, sql, cancellationToken);
            await using var record = new NpgsqlCommand("INSERT INTO assignments.schema_versions (version) VALUES (@version);", connection, transaction);
            record.Parameters.AddWithValue("version", version);
            await record.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public static async Task SeedDevelopmentAsync(string connectionString, TimeProvider clock, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            INSERT INTO assignments.assignments
                (id, course_id, group_id, scope, published_lab_revision_id, available_from_utc, due_at_utc,
                 max_attempts, allow_start_after_deadline, status)
            VALUES (@id, @course, NULL, 1, 'revision-demo-1', NULL, @due, 2, false, 1)
            ON CONFLICT (id) DO NOTHING;
            """, connection);
        command.Parameters.AddWithValue("id", DevelopmentAssignmentId);
        command.Parameters.AddWithValue("course", DevelopmentCourseId);
        command.Parameters.AddWithValue("due", clock.GetUtcNow().AddDays(14).ToUniversalTime());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
