using System.Data.Common;
using Microsoft.EntityFrameworkCore.Storage;
using Platform.Identity.Persistence;

// IDN-11 TIM 09
namespace Platform.Api.Modules.SessionSecurity.Sessions;

/// <summary>
/// #485: <see cref="IOpenIdentityTransaction"/> over the request's <see cref="PlatformIdentityDbContext"/>, the same
/// scoped context <see cref="IdentitySessionRotationStore"/> and the Identity stores use.
/// </summary>
internal sealed class OpenIdentityTransaction(PlatformIdentityDbContext db) : IOpenIdentityTransaction
{
    public DbTransaction? Current => db.Database.CurrentTransaction?.GetDbTransaction();
}
