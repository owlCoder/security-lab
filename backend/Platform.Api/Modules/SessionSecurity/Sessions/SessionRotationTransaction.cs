using System.Data.Common;
using Microsoft.EntityFrameworkCore.Storage;
using Platform.Identity.Persistence;

// IDN-11 TIM 09
namespace Platform.Api.Modules.SessionSecurity.Sessions;

/// <summary>
/// #485: scoped <see cref="ISessionRotationTransaction"/>. <see cref="TryJoin"/> accepts only the transaction that is
/// open on the request's <see cref="PlatformIdentityDbContext"/> (the context <see cref="IdentitySessionRotationStore"/>
/// uses), and only one at a time; <see cref="Leave"/> clears it.
/// </summary>
internal sealed class SessionRotationTransaction(PlatformIdentityDbContext db) : ISessionRotationTransaction
{
    public DbTransaction? Current { get; private set; }

    public bool TryJoin(DbTransaction transaction)
    {
        if (Current is not null
            || db.Database.CurrentTransaction?.GetDbTransaction() is not { } open
            || !ReferenceEquals(open, transaction))
        {
            return false;
        }

        Current = transaction;
        return true;
    }

    public void Leave() => Current = null;
}
