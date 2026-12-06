# Project component: IDN-04 — Password change and account recovery

**Team:** Team 7 (SCUTUM)
**Student:** See [Team contribution record](../../team-7/TEAM_CONTRIBUTIONS.md); individual responsibilities and student identifiers require student confirmation.
**Specification requirements:** IDN-04 (J — core), §4.1, printed p. 6; relevant shared SEC/OPS controls, §§7–8.
**Status:** Working final-documentation draft; source inventory and selected implementation details reviewed at main `3501bb69`. Final acceptance evidence is pending.

## Responsibilities and boundaries

IDN-04 covers password change and account recovery. The minimum acceptance criterion is that a reset token expires, is single-use, and does not reveal account existence. The password-change flow is part of IDN-04, not a separate assigned requirement. Login, MFA policy, account status, access policy and audit infrastructure are shared dependencies, not additional Team 7 assignments.

The public reset request is distinct from an authenticated password change. A request must not grant a session or expose whether an account exists. Completion must validate the recovery credential before changing the password. The controller, recovery request/worker, completion store and SMTP transport are reviewed below. The authenticated password-change service/store and its audit behavior remain to be inspected.

### Implementation inventory

Under `backend/Platform.Identity/`:

| Responsibility | Implementation |
|---|---|
| Recovery request and background processing | `Services/PasswordReset/PasswordResetRequestService.cs`, `PasswordResetRequestQueue.cs`, `PasswordResetRequestWorker.cs` |
| Token generation and issuance | `Services/PasswordReset/ResetTokenGenerator.cs`, `PasswordResetTokenIssuer.cs` |
| Delivery | `Services/PasswordReset/SmtpPasswordResetLinkSender.cs`, `SmtpPasswordResetMailTransport.cs` |
| Recovery completion and redemption | `Services/PasswordReset/PasswordResetCompletionService.cs`, `PasswordResetRedemptionService.cs` |
| Persistence and account lookup | `Persistence/PasswordReset/EfPasswordResetTokenStore.cs`, `EfPasswordResetCompletionStore.cs`, `EfPasswordResetAccountReader.cs`, `EfPasswordResetRecipientReader.cs` |
| Domain and mapping | `Models/PasswordReset/PasswordResetToken.cs`, `Persistence/Configurations/PasswordResetTokenConfiguration.cs` |
| Schema migration | `Migrations/20261204202407_AddPasswordResetTokens.cs` |

The API entry point is `backend/Platform.Api/Controllers/Identity/PasswordController.cs`. It depends on `IPasswordResetRequestService`, `IPasswordResetCompletionService` and `IPasswordChangeService`. Access policy is `PasswordResetAccessPolicy` (`identity.password.reset`, v1). The reset actions accept a request without a resource; this is not an authorization bypass for unrelated actions.

## Component architecture

The following is a logical component view of the reviewed interfaces and source inventory. The recovery completion transaction is reviewed below; the authenticated password-change service/store remains subject to source verification.

```mermaid
flowchart LR
    Client[Browser / API client] --> API[PasswordController]
    API --> Policy[PasswordResetAccessPolicy / rate limiting]
    API --> Request[IPasswordResetRequestService]
    Request --> Queue[PasswordResetRequestQueue]
    Queue --> Worker[PasswordResetRequestWorker]
    Worker --> Reader[IPasswordResetAccountReader]
    Reader --> DB
    Worker --> Issuer[IPasswordResetTokenIssuer]
    Issuer --> RNG[ResetTokenGenerator]
    Issuer --> Store[IPasswordResetTokenStore]
    Store --> DB[(PostgreSQL Identity)]
    Issuer --> Sender[IPasswordResetLinkSender]
    Sender --> SMTP[SMTP mail transport]
    API --> Completion[IPasswordResetCompletionService]
    Completion --> CompletionStore[IPasswordResetCompletionStore]
    CompletionStore --> DB
    CompletionStore --> Sessions[(Identity sessions)]
    API --> Change[IPasswordChangeService]
```

## Data flow diagram

The external client and mail infrastructure are outside the Identity trust boundary. Token generation, hashing, expiry and storage are server-side. The diagram is a logical view, not evidence that a deployed email exchange was exercised.

```mermaid
flowchart LR
    U[User / browser]
    M[Mail infrastructure]
    subgraph S[Server trust boundary]
        A[Request validation and recovery request]
        B[Background token issuance]
        C[Completion service]
        D[(Identity token and account data)]
        R[(Identity sessions)]
        E[Delivery adapter]
    end
    U -->|Email| A
    A -->|Generic response| U
    A -->|Queued request| B
    B -->|Token hash and timestamps| D
    B -->|Raw token and expiry| E
    E -->|Recovery link| M
    M -->|Recovery message| U
    U -->|Token and new password| C
    C -->|Consume token, change password and invalidate other unused tokens| D
    C -->|Revoke unrevoked sessions in same transaction| R
    C -->|Controlled result| U
```

## API contracts

Base route: `/api/auth`. All three actions are POST and set `Cache-Control: no-store`.

| Endpoint | Body | Guard |
|---|---|---|
| `/api/auth/password-reset/request` | `PasswordResetRequest(Email)` | Anonymous; `PasswordResetRequest` access action; `PasswordReset` rate-limit policy |
| `/api/auth/password-reset/complete` | `PasswordResetCompletionRequest(Token, NewPassword)` | Anonymous; `PasswordResetComplete` access action; `PasswordReset` rate-limit policy |
| `/api/auth/password-change` | `PasswordChangeRequest(CurrentPassword, NewPassword)` | `PasswordChange` access action and rate-limit policy; active authenticated session and per-account lease |

| Operation | HTTP outcomes in the controller |
|---|---|
| Request | 202 with generic accepted message; 400 `invalid_email` for rejected email format |
| Complete | 204 on completion; 400 `invalid_reset_token` or `invalid_new_password`; 503 `password_reset_unavailable` |
| Change | 204 on success; 401 invalid session or `invalid_current_password`; 400 `invalid_new_password`; 503 `password_change_unavailable`; per-account 429 `rate_limited` with `Retry-After` and `X-Correlation-ID` |

Shared middleware and framework validation can return additional errors before the controller executes. On password-change success or service-reported unauthenticated outcome, the controller clears session and CSRF cookies. The request and completion DTOs redact `ToString()`. The password-change DTO, access/CSRF middleware wiring and exact configured limits require further review.

## Recovery request and completion workflow

1. `PasswordResetRequestService` validates email length (1–254), rejects control characters, normalizes the email and requires an exact parsed address. It attempts to queue the address and returns the same accepted result even on enqueue failure. No account lookup occurs synchronously in this service.
2. `PasswordResetRequestWorker` creates a scoped background service context, looks up an active account and calls the issuer only if a non-empty account ID is returned. Thus a syntactically valid public request does not disclose account existence through its HTTP status or message; this is not a proof of all possible timing side channels.
3. The issuer generates, hashes and persists the recovery token before delivery. An accepted HTTP request does not guarantee delivery. Queue limits, link construction and recipient lookup remain to be reviewed.
4. Completion validates the token fingerprint and the new-password policy before calling `EfPasswordResetCompletionStore`.
5. The store refuses an existing transaction, begins a `ReadCommitted` transaction, finds the token owner, locks the active `identity.accounts` row, rejects conflicting tracked changes and locks the matching token row using parameterized SQL `FOR UPDATE`.
6. The store checks eligibility before hashing the password, rechecks server time after hashing, rejects clock reversal and normalizes the timestamp to PostgreSQL microseconds. The conditional update requires matching ID, owner and hash, `created_at <= now < expires_at`, unused state and the unset usage timestamp; exactly one row must be changed.
7. In the same transaction the store updates `identity.accounts.PasswordHash`, deletes other unused reset tokens belonging to that account, and revokes all of its unrevoked session rows. It commits only after these operations; early returns before commit dispose the uncommitted transaction. A success is reported only after commit; an infrastructure exception is mapped by the completion service to unavailable. A lost commit acknowledgement may leave the outcome uncertain.
8. The completion store shown has no audit writer dependency or explicit audit write. Do not claim that reset completion records an audit event atomically; review the surrounding audit wiring and applicable requirements separately. The authenticated password-change implementation also needs its own review.

## SMTP delivery boundary

`SmtpPasswordResetMailTransport` uses MailKit, a linked 20-second timeout, TLS 1.2/1.3, certificate revocation checking and mandatory `SecureSocketOptions.StartTls`. Authentication is attempted only after a secure connection is established and advertised authentication support is confirmed; sending requires authenticated state. It accepts one recipient, plain-text content, no CC/BCC, no attachments or alternate views. Timeout and transport failures have controlled results and generic logs. A successful send means SMTP acceptance, not proof of inbox delivery; failure during disconnect does not reverse server acceptance. No real institutional SMTP delivery is claimed.

## Token lifecycle and cryptography

- `ResetTokenGenerator` uses 32 random bytes (256 bits) from `RandomNumberGenerator.GetBytes`. It encodes them as 43 unpadded Base64URL characters.
- Validation enforces the exact alphabet, length and canonical trailing bits. The token's ASCII representation is hashed with SHA-256 and encoded as 64 uppercase hexadecimal characters. `VerifyHash` uses `CryptographicOperations.FixedTimeEquals` for valid hashes.
- `PasswordResetTokenIssuer` uses server-side UTC from `TimeProvider`; lifetime is 30 minutes. It rejects invalid account identifiers and unrepresentable expiry values.
- The issuer saves the domain token containing its hash before sending the raw token to the link sender. It checks expiry again before delivery. Persistence or delivery failures are logged with generic messages, not token values.
- Cancellation is propagated; issuance failure is not treated as an authentication success.
- The completion store and request service above provide source-level evidence for all three minimum criteria. Positive, negative and concurrent executable evidence at the final revision is still required.

## Persistence and database invariants

`PasswordResetTokenConfiguration` maps `password_reset_tokens` in the Identity context. The record has `id`, `user_id`, `token_hash`, `created_at`, `expires_at`, `is_used`, `used_at`. The primary key is `id`, the FK references `UserAccount` with cascade deletion, and fields are required. `ux_password_reset_tokens_token_hash` is unique; `ix_password_reset_tokens_user_expiry` covers user and expiry.

| CHECK constraint | Invariant |
|---|---|
| `ck_password_reset_tokens_hash_format` | Exactly 64 uppercase ASCII hexadecimal characters |
| `ck_password_reset_tokens_valid_ids` | Neither identifier is the empty GUID |
| `ck_password_reset_tokens_valid_lifetime` | Both timestamps finite; expiry strictly after creation |
| `ck_password_reset_tokens_usage_state` | Unused: `used_at = -infinity`; used: `created_at <= used_at < expires_at` |

The row-level checks reject inconsistent states. They are not by themselves a guarantee against concurrent reuse; that guarantee requires the completion/consumption operation to condition its update and transaction on the current state. The completion store uses row locks and a conditional update as described above; confirm with the transaction and concurrency tests before closing this criterion.

## Security requirements and threat evidence

Test classes are confirmed by the repository inventory. Individual test names and execution results at the final revision remain to be captured in Team 7 test evidence.

| Threat / requirement | Control to verify | Relevant test class | Evidence status |
|---|---|---|---|
| Token prediction / SEC-02 | CSPRNG and SHA-256 | `ResetTokenGeneratorTests` | Source reviewed; final execution pending |
| Expired token / IDN-04, OPS-09 | Server expiry and valid lifetime | `PasswordResetTokenTests`, `PasswordResetCompletionWorkflowTests` | Issuance, completion and DB rules reviewed; final run pending |
| Replay / IDN-04 | Conditional single-use consumption | `PasswordResetCompletionConcurrencyTests`, `PasswordResetCompletionTransactionTests` | Transaction source reviewed; exact assertions and result pending |
| Enumeration / IDN-04 | Generic request outcome | `PasswordResetRequestServiceTests`, `PasswordResetApiIntegrationTests` | Generic request path reviewed; exact HTTP test result pending |
| Account isolation / SEC-01 | Account binding and server validation | `PasswordResetCompletionIsolationTests` | Class present; final execution pending |
| Malformed input / SEC-05 | Canonical token validation and DTO validation | `ResetTokenGeneratorTests`, `PasswordResetApiIntegrationTests` | Generator reviewed; API evidence pending |
| API abuse / SEC-04 | Reset rate-limiting policy | `PasswordResetApiIntegrationTests` | Attribute verified; limits and test result pending |
| Mail interception / SEC-02 | Secure SMTP configuration and transport | `SmtpPasswordResetStartTlsIntegrationTests`, `SmtpPasswordResetTlsAuthenticationTests` | Transport source reviewed; exact test execution pending |
| Partial state or stale session / SEC-03 | Completion transaction and session handling | `PasswordResetCompletionTransactionTests`, `PasswordResetLoginConcurrencyIntegrationTests` | Reset transaction source reviewed; test result pending |
| Invalid DB row / OPS-05 | Four CHECK constraints and indexes | `PasswordResetTokenConfigurationTests` | Mapping reviewed; final migration/test evidence pending |

## Evidence of work and run instructions

Source paths and the migration above are confirmed on the reviewed main revision. Verified Git evidence is listed in [TEAM_CONTRIBUTIONS.md](../../team-7/TEAM_CONTRIBUTIONS.md).

From the repository root, using an isolated development environment as described in [DEVELOPMENT.md](../../DEVELOPMENT.md):

```powershell
dotnet restore backend/SecurityLab.slnx
dotnet build backend/SecurityLab.slnx --no-restore
dotnet test backend/Platform.Identity.Tests/Platform.Identity.Tests.csproj --no-restore --filter "FullyQualifiedName~PasswordReset|FullyQualifiedName~ResetToken|FullyQualifiedName~PasswordChange"
```

The filter is a focused run, not a replacement for the full Identity and solution-wide test runs. Use synthetic test accounts only. Do not point integration tests at shared or production data.

Configuration types expose `PasswordReset:FrontendUrl` and `PasswordReset:Smtp:{Host,Port,Username,Password,FromAddress}`. Never store actual SMTP credentials, token values or passwords in Git. Transport validation is reviewed above; verify link-sender validation and actual development configuration before publishing a deployment runbook.

## Next steps

Complete authenticated password-change, queue, link-sender, audit and frontend review, record precise positive and negative test cases, demonstrate both password change and recovery using a disposable environment, confirm migrations and audit/session behavior, and capture test date, revision, test name and actual outcome as required by specification §8.1. Actual institutional email delivery is not claimed by this draft.
