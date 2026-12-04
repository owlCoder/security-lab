using System.Data.Common;

// IDN-11 TIM 09
namespace Platform.Api.Modules.SessionSecurity.Sessions;

/// <summary>
/// #485: the transaction a caller has opened on the request's identity database context, if any. The session
/// rotation joins it, so a caller such as the MFA enrollment commits its own change and the rotation together.
/// </summary>
public interface IOpenIdentityTransaction
{
    /// <summary>The open transaction, or null when the request has none and the rotation commits on its own.</summary>
    DbTransaction? Current { get; }
}
