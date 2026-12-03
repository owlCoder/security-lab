using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Team21.Acc.Core.Common;

namespace Team21.Acc.Tests.Courses;

/// <summary>
/// Converts provider failures into results for the real database checks.
/// An unavailable database cannot satisfy a constraint or concurrency check.
/// </summary>
internal static class CourseDatabaseResult
{
    public static readonly Error InvalidData =
        Error.Validation("The database rejected invalid course data.");
    public static readonly Error DuplicateData =
        Error.Conflict("The database rejected duplicate course data.");
    public static readonly Error ConcurrentChange =
        Error.Conflict("Course data was modified concurrently.");
    public static readonly Error RelatedData =
        Error.Conflict("The database rejected a change to referenced course data.");
    public static readonly Error Unavailable =
        Error.Internal("The course database operation could not be completed.");
    public static readonly Error Canceled =
        Error.Internal("The course database operation was canceled.");

    public static async Task<Result<int>> ExecuteAsync(Func<Task<int>> operation)
    {
        try
        {
            return await operation();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrentChange;
        }
        catch (DbUpdateException failure)
        {
            return failure.InnerException switch
            {
                SqliteException sqlite => FromSqlite(sqlite),
                PostgresException postgres => FromPostgres(postgres),
                _ => Unavailable
            };
        }
        catch (SqliteException failure)
        {
            return FromSqlite(failure);
        }
        catch (PostgresException failure)
        {
            return FromPostgres(failure);
        }
        catch (OperationCanceledException)
        {
            return Canceled;
        }
        catch (Exception)
        {
            return Unavailable;
        }
    }

    private static Error FromSqlite(SqliteException failure) => failure.SqliteExtendedErrorCode switch
    {
        275 or 1299 => InvalidData, // CHECK / NOT NULL
        1555 or 2067 => DuplicateData, // PRIMARY KEY / UNIQUE
        787 => RelatedData, // FOREIGN KEY
        1811 when failure.Message.Contains("FOREIGN KEY constraint failed", StringComparison.Ordinal)
            => RelatedData, // SQLite implements RESTRICT through a trigger
        _ => Unavailable
    };

    private static Error FromPostgres(PostgresException failure) => failure.SqlState switch
    {
        PostgresErrorCodes.CheckViolation or PostgresErrorCodes.NotNullViolation => InvalidData,
        PostgresErrorCodes.UniqueViolation => DuplicateData,
        PostgresErrorCodes.ForeignKeyViolation => RelatedData,
        _ => Unavailable
    };
}
