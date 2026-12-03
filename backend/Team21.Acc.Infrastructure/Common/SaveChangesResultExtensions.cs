using Microsoft.EntityFrameworkCore;
using Npgsql;
using Team21.Acc.Core.Common;

namespace Team21.Acc.Infrastructure.Common;

/// <summary>
/// The one place where EF Core's save failures become a <see cref="Result"/>. EF and Npgsql report a lost
/// race only by throwing; services call this instead of SaveChangesAsync and get a Conflict error back,
/// so no service contains try/catch.
/// </summary>
public static class SaveChangesResultExtensions
{
    /// <summary>
    /// Saves the tracked changes. A concurrency token mismatch, or a unique violation on
    /// <paramref name="uniqueConstraint"/> when one is given, answers <paramref name="conflict"/>.
    /// Any other failure (database down, a different constraint) is not a business outcome and propagates.
    /// </summary>
    public static async Task<Result> SaveChangesAsResultAsync(
        this ITeamDbContext context,
        Error conflict,
        string? uniqueConstraint = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return conflict;
        }
        catch (DbUpdateException ex) when (
            uniqueConstraint is not null &&
            ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            } postgres &&
            postgres.ConstraintName == uniqueConstraint)
        {
            return conflict;
        }
    }
}
