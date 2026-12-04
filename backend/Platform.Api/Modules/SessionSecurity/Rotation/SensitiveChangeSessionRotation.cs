using System.Data.Common;
using Platform.Identity.Interfaces.Sessions;
using Platform.Identity.Models.Sessions;
using Platform.Api.Modules.SessionSecurity.Sessions;
using Platform.SessionSecurity.Contracts;
using Platform.SessionSecurity.Domain;

// IDN-11 TIM 09
namespace Platform.Api.Modules.SessionSecurity.Rotation;

/// <summary>
/// IDN-06 / IDN-11 (#485): <see cref="ISensitiveChangeSessionRotation"/> over <see cref="IRotateSessionUseCase"/>.
/// The caller (MfaService.ConfirmEnrollAsync) has opened a transaction on the request's identity database context.
/// For the duration of this call only, <see cref="SessionRotationTransaction"/> names that transaction, so
/// <see cref="IdentitySessionRotationStore"/> and
/// <see cref="Platform.Api.Modules.SessionSecurity.Audit.AuditSessionSecurityAuditWriter"/> join it explicitly: the
/// rotation and its <c>session.rotated</c> record are committed or rolled back with the caller's change.
/// </summary>
/// <remarks>
/// No cookie is written here: the caller commits first and only then hands the new token to the client, so a
/// rolled-back rotation never reaches the browser. The caller has already checked the re-authentication and that
/// the session is Active (it holds the row lock), so only the trigger of this port is used.
/// </remarks>
internal sealed class SensitiveChangeSessionRotation(
    IRotateSessionUseCase rotateSessionUseCase,
    SessionRotationTransaction rotationTransaction,
    ILogger<SensitiveChangeSessionRotation> logger) : ISensitiveChangeSessionRotation
{
    public async Task<RotatedSession?> RotateInTransactionAsync(
        string rawToken,
        Guid userId,
        string correlationId,
        DbTransaction transaction,
        CancellationToken ct)
    {
        // Outside the caller's transaction the rotation would commit on its own: refuse instead.
        if (!rotationTransaction.TryJoin(transaction))
        {
            logger.LogError("Session rotation refused: it must run in the caller's open identity transaction.");
            return null;
        }

        var request = new RotateSessionRequest(
            rawToken,
            userId.ToString("D"),
            RotationTrigger.ReauthenticatedForSensitiveChange,
            SessionPrivilegeLevel.Authenticated,
            correlationId);

        SessionRotationResult result;
        try
        {
            result = await rotateSessionUseCase.RotateAsync(request, ct);
        }
        finally
        {
            // Only this call joins; a later rotation in the same request commits and audits on its own.
            rotationTransaction.Leave();
        }

        return result is { Succeeded: true, NewToken: { } newToken, AbsoluteExpiresAt: { } expiresAt }
            ? new RotatedSession(newToken, expiresAt)
            : null;
    }
}
