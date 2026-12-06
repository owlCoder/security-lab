# Project component: IDN-09 — MFA backup codes

**Team:** Team 7 (SCUTUM)
**Student:** See [Team contribution record](../../team-7/TEAM_CONTRIBUTIONS.md); individual responsibilities and student identifiers require student confirmation.
**Specification requirements:** IDN-09 (P — extension), §4.1, printed p. 7; relevant shared SEC/OPS controls, §§7–8.
**Status:** Planned implementation integrated; PR #619 merged at `2ae9d56e`. Final acceptance verification at main `3501bb69` is pending.

## Responsibilities and boundaries

IDN-09 provides recovery codes for the MFA flow. Its three minimum acceptance conditions are single use, storage of a secure fingerprint only, and recording of use. It does not replace ordinary password login, account status checks or the shared MFA/session policy. The client is not a security boundary.

### Implementation inventory

Under `backend/Platform.Identity/`:

| Responsibility | Implementation |
|---|---|
| Generation and hashing | `Services/BackupCodeGenerator.cs`, `Interfaces/IBackupCodeGenerator.cs` |
| Domain invariants | `Models/BackupCodeRecord.cs`, `Helpers/Mfa/BackupCodeHashValidator.cs` |
| Generation | `Services/Mfa/BackupCodeGenerationService.cs`, `AuthenticatedBackupCodeGenerationService.cs` |
| Redemption and MFA completion | `Services/Mfa/BackupCodeRedemptionService.cs`, `BackupCodeMfaVerificationService.cs` |
| Storage | `Persistence/Mfa/EfBackupCodeStore.cs`, `Entities/BackupCodeStorageEntry.cs` |
| Mapping and migrations | `Persistence/Configurations/BackupCodeStorageEntryConfiguration.cs`, `Migrations/20261205142803_AddMfaBackupCodes.cs`, `Migrations/20261206042816_HardenMfaBackupCodeConstraints.cs` |

API: `backend/Platform.Api/Controllers/Identity/BackupCodesController.cs`, `BackupCodeAccessPolicy`, `BackupCodeGenerationAccountRateLimiter`, generation DTOs and the shared `MfaVerifyRequest`. Frontend inventory: `frontend/src/api/backupCodes.ts`, `components/mfa/BackupCodeVerificationForm.tsx`, `BackupCodesPanel.tsx`, `backupCodeMessages.ts` and associated tests. Audit module inventory includes `MfaBackupCodeAuditService` and `IMfaBackupCodeAuditService`. Verification audit wiring is reviewed below. Generation audit persistence and frontend behavior require final source verification.

## Component architecture

```mermaid
flowchart LR
    UI[Browser / MFA UI] --> API[BackupCodesController]
    API --> Access[Access policy / rate limits]
    API --> Gen[IAuthenticatedBackupCodeGenerationService]
    Gen --> Core[IBackupCodeGenerationService]
    Core --> RNG[IBackupCodeGenerator]
    Core --> Store[IBackupCodeStore]
    API --> Verify[IBackupCodeMfaVerificationService]
    Verify --> Redeem[IBackupCodeRedemptionService]
    Redeem --> Consume[IBackupCodeConsumption]
    Store --> DB[(PostgreSQL Identity)]
    Consume --> DB
    Verify --> Session[Shared MFA and session services]
    Verify --> Audit[Transactional and rejection audit]
    Store --> Audit
```

The logical view separates recovery-code processing from shared access, session and audit responsibilities. Verification transaction and audit edges are reviewed below. Generation persistence and its audit mapping require final review.

## Data flow diagram

```mermaid
flowchart LR
    U[User / browser]
    subgraph S[Server trust boundary]
        G[Generate / replace codes]
        H[Hash and validate]
        V[Verify and consume]
        R[Rotate session]
        D[(Identity backup-code rows)]
        A[(Audit events)]
    end
    U -->|Active session and current password| G
    G --> H
    H -->|Only hash and record metadata| D
    G -->|New code set after success| U
    G --> R
    U -->|MFA session and submitted code| V
    V -->|Conditional consumption| D
    V -->|Successful authentication transition| R
    V -->|Restricted event metadata| A
    R -->|Session and CSRF cookies| U
    V -->|Controlled success or rejection| U
```

The user necessarily receives the newly generated raw codes at generation and supplies a raw code for verification. This intentional credential delivery is distinct from database storage, audit payloads, diagnostic logs and subsequent retrieval. The generation response is non-cacheable. Users must protect the returned codes outside the platform.

## API contracts

Base route: `/api/auth/mfa/backup-codes`. Both endpoints are POST, use `Cache-Control: no-store`, and are guarded by the shared access middleware and rate-limiting policies.

| Endpoint | Body | Access and validation |
|---|---|---|
| `/generate` | `BackupCodeGenerationRequest(CurrentPassword)` | Active authenticated identity with non-empty user ID/session handle; required password, max 128 characters; generation rate limit and per-account lease |
| `/verify` | `MfaVerifyRequest(Code)` | `BackupCodeVerify` access action and `MfaVerify` rate limit; verification service receives the session cookie and code |

`BackupCodeAccessPolicy` (`identity.mfa.backup.codes`, v1) denies resource-bearing requests and unknown actions. Generation requires active account state and a valid non-empty GUID. The policy permits the verify action to reach its service-level authentication checks; this does not itself authenticate the caller.

| Outcome | Generate | Verify |
|---|---|---|
| Success | 200; `BackupCodeGenerationResponse.Codes` plus rotated session and CSRF cookies | 200; rotated active session and CSRF cookies |
| Rejected | 401 `invalid_mfa` | 401 `invalid_mfa` for unsuccessful MFA outcomes not explicitly mapped otherwise |
| Invalid request | Framework DTO validation | 400 `invalid_request` for the corresponding service outcome |
| Invalid session | 401; session cookie deleted and CSRF cleared | Same behavior |
| Unavailable / failed rotation | 503 `mfa_unavailable` | 503 `mfa_unavailable` |
| Throttled | Rate-limit middleware; per-account 429 `rate_limited`, `Retry-After`, `X-Correlation-ID` | Shared MFA verification rate-limit middleware |

The controller sets the new session cookie and issues a CSRF token bound to it on successful rotation. Both generation DTOs redact `ToString()`. Confirm exact middleware CSRF enforcement and configured limits in the final review; the controller alone does not prove every middleware guarantee.

## Cryptographic design and lifecycle

- Each code contains 16 cryptographically random bytes (128 bits) generated using .NET `RandomNumberGenerator.Fill`. The representation consists of four groups of eight hexadecimal characters separated by hyphens (35 characters).
- Validation accepts ASCII hexadecimal digits in the four groups and requires the separators in fixed positions. SHA-256 hashes the uppercase-normalized representation including separators, yielding a 64-character uppercase hexadecimal fingerprint.
- `VerifyHash` compares decoded hash bytes with `CryptographicOperations.FixedTimeEquals`. The generator clears temporary byte buffers using `ZeroMemory`; this is not a guarantee of zeroization of managed strings.
- Generation builds ten unique hashes with at most thirty generation attempts. If a complete valid set cannot be created or persisted, the operation returns an unsuccessful outcome rather than issuing a partial set.
- The authenticated generation path binds replacement to the verified credential stamp, session and account. It returns codes only after the store reports success and a rotated session is available. The storage implementation performs replacement of unused codes; prior used/revoked records remain history according to the reviewed design.
- A single-use code progresses from available to consumed or revoked. The storage path conditions consumption on the account and code fingerprint and an eligible row; database checks also reject simultaneous consumed/revoked state. Row-level CHECK constraints alone do not prevent replay or reverse transitions: the atomic application operation is essential.

## Authenticated generation and MFA verification

### Generation

`AuthenticatedBackupCodeGenerationService` requires the session token, current password and correlation ID. It resolves a live `AuthLevel.Active` session, requires MFA enabled, retrieves the account email and verifies the current password with `ICredentialVerifier`. The verified account must match the session, have active status and provide a credential stamp. The session is checked again before invoking `GenerateForVerifiedSessionAsync`. The generation service passes the session and verified stamp to `TryReplaceForVerifiedSessionAsync`; no codes are returned if the store fails or a rotated session is missing. This source review confirms the authorization chain, not the complete store transaction or every audit event at the final baseline.

### Verification and audit

`BackupCodeMfaVerificationService` requires a live `AuthLevel.MfaPending` session. It begins an MFA unit of work, locks the pending session and the backup-code verification state, and invokes `BackupCodeRedemptionService` with the server-derived account ID. Redemption validates the code representation, computes a canonical fingerprint and delegates to `IBackupCodeConsumption.TryConsumeAsync(userId, codeHash, now)`. The persistence implementation must enforce one-time use atomically.

On successful redemption, the service rechecks session activity, resets backup-code attempts, replaces the pending session with an active session and writes two mandatory success audit records via `IdentityAuditProducer.MfaVerifiedAsync` and `BackupCodeRedeemedAsync`, both using `work.Transaction`. It commits only if both return `IsRecorded`. If either fails, it returns unavailable without committing; the transaction is disposed. Session cookies are issued by the controller only after the service returns success.

On rejected redemption, failed-attempt state is recorded and committed. At the attempt limit the pending token is revoked and a denial audit is attempted. `BackupCodeRejectedAsync` is invoked for `InvalidCode` outside the successful-use transaction, as a best-effort audit path; the successful-use requirement is not dependent on this rejection event. Invalid session and infrastructure failure paths return controlled outcomes.

The identity producer maps successful use to `AuditEventTypes.AuthMfaBackupCodeRedeemed` and rejection to `AuditEventTypes.AuthMfaBackupCodeRejected`, with a server-confirmed account resource, user context and correlation ID, not raw codes or hashes. `MfaBackupCodeAuditService` also exposes generated, redeemed, rejected and revoked event mappings; its presence alone does not prove that every production workflow invokes it. Verify generation and revocation audit events in the store and catalog separately.

## Persistence and database invariants

`identity.backup_codes` has the primary key `id`, an FK to the account (`user_id`, cascade deletion), unique `(user_id, code_hash)` index `ix_backup_codes_user_id_code_hash`, and required `created_at`, `is_used`, `used_at`, `is_revoked`, `revoked_at` fields in addition to the hash and identifiers. The hash has max length 64; both state flags default to false.

| CHECK constraint | Invariant |
|---|---|
| `ck_backup_codes_valid_ids` | Non-empty record and account GUIDs |
| `ck_backup_codes_hash_format` | Exactly 64 uppercase hexadecimal characters |
| `ck_backup_codes_created_at` | Finite creation time, after .NET minimum and within PostgreSQL microsecond upper bound |
| `ck_backup_codes_usage_state` | Unused timestamp sentinel or finite used time no earlier than creation, within representable upper bound |
| `ck_backup_codes_revocation_state` | Non-revoked timestamp sentinel or finite revocation time no earlier than creation, within representable upper bound |
| `ck_backup_codes_exclusive_state` | Used and revoked cannot both be true |

The timestamp sentinel is PostgreSQL `-infinity`, representing the unset state in the existing Npgsql mapping. Migration `20261206042816_HardenMfaBackupCodeConstraints` adds the six checks; existing key/index/FK definitions remain. The schema is not a separate authentication boundary; storage and API authorization remain necessary. An upgrade against existing inconsistent data can fail; do not silently delete historical data to make a migration pass.

## Security requirements and threat evidence

Relevant test classes below exist on the reviewed main. Exact per-method outcomes at the latest main revision are pending. Prior branch-level evidence must not be mistaken for a fresh main run.

| Threat / requirement | Control | Relevant test class | Evidence status |
|---|---|---|---|
| Guessable code / SEC-02 | 128-bit CSPRNG, validated representation | `BackupCodeGeneratorSecurityTests`, `BackupCodeGeneratorTests` | Source reviewed; final run pending |
| Credential leakage / IDN-09 | Hash-only persistence and redacted DTOs | `BackupCodeGeneratorTests`, `EfBackupCodeStoreTests`, `BackupCodesHttpIntegrationTests` | Generator and schema reviewed; final evidence pending |
| Replay / IDN-09 | Atomic eligible-row consumption | `BackupCodeRedemptionServiceTests`, `BackupCodeConcurrencyTests` | Earlier implementation/regression reviewed; final evidence pending |
| Concurrent replacement / IDN-09 | Transactional replacement of unused codes | `EfBackupCodeStoreTests`, `BackupCodeConcurrencyTests` | Prior persistence tests; final evidence pending |
| Cross-account misuse / SEC-01 | Account-bound lookup and active session validation | `BackupCodesHttpIntegrationTests`, `EfBackupCodeStoreTests` | Controller reviewed; final evidence pending |
| Session abuse / SEC-03 | Shared session/CSRF protection and rotation | `AuthenticatedBackupCodeGenerationIntegrationTests`, `BackupCodeMfaVerificationIntegrationTests` | Controller rotation verified; final evidence pending |
| Excess requests / SEC-04 | Per-account generation lease and API limit policies | `BackupCodesHttpIntegrationTests` | Guard verified; final execution pending |
| Malformed inputs / SEC-05 | Canonical validation and constraints | `BackupCodeRecordTests`, `BackupCodeStorageEntryConfigurationTests` | Source reviewed; final evidence pending |
| Missing audit / IDN-09 | Record successful use; verify transaction rollback on mandatory audit failure | `BackupCodeMfaVerificationIntegrationTests` | PR #616 and mandatory transactional audit source reviewed; final run pending |
| Invalid state / OPS-05 | Six DB checks, unique index and FK | `BackupCodeStorageEntryConfigurationTests` | Source reviewed; PR #619 merged; final migration evidence pending |

## Evidence of work

| Pull request | Recorded contribution |
|---|---|
| #612 | API access and HTTP security integration |
| #616 | Backup-code audit workflow integration |
| #617 | Domain validation hardening |
| #618 | Persistence validation hardening |
| #619 | Database CHECK constraints and integration tests (`14cb74fb`, merged `2ae9d56e`) |

This is a partial integration history, not an exhaustive individual contribution register. The previous branch-level Identity regression at `14cb74fb` reported 1528 passed, zero failed and zero skipped on 2026-12-06; it was a filtered regression run, not the complete current-main suite. The earlier 1512 result preceded the rebase incorporating PR #618. Record final exact test names and results separately.

## Run instructions

From the repository root with disposable test data and the prerequisites in [DEVELOPMENT.md](../../DEVELOPMENT.md):

```powershell
dotnet restore backend/SecurityLab.slnx
dotnet build backend/SecurityLab.slnx --no-restore
dotnet test backend/Platform.Identity.Tests/Platform.Identity.Tests.csproj --no-restore --filter "FullyQualifiedName~BackupCode"
```

Run the complete Identity project and solution-wide regression separately. For schema verification use `PlatformIdentityDbContext`, not `AccountDbContext`. A no-pending-model-changes result does not prove a real upgrade or downgrade. Frontend `npm run build` includes TypeScript checking and Vite build; `npm test` runs Vitest. No standalone lint or typecheck script is declared in the reviewed package.json. Do not run migrations against a shared or production database as part of this demonstration.

## Next steps

Review generation store audit wiring, exact middleware configuration, frontend source and test methods on the latest main. Confirm positive and negative demonstrations (generation, MFA recovery, reuse denial, revoked-code denial, wrong-account denial), exact audit event metadata and persistence, dependency failure behavior, final migrations, and the dated executable evidence required by §8.1. Update the individual contribution record and KT2 runbook before final acceptance.
