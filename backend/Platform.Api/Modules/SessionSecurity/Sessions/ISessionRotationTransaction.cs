using System.Data.Common;

// IDN-11 TIM 09
namespace Platform.Api.Modules.SessionSecurity.Sessions;

/// <summary>
/// #485: the caller's transaction that the current rotation was explicitly asked to join. It is set only while
/// <see cref="Rotation.SensitiveChangeSessionRotation"/> runs (the MFA enrollment), so every other rotation (login,
/// the privilege-change hook) commits on its own and audits outside any transaction, even when some transaction
/// happens to be open on the request's identity database context.
/// </summary>
public interface ISessionRotationTransaction
{
    /// <summary>The transaction to join, or null when the rotation commits on its own.</summary>
    DbTransaction? Current { get; }
}
