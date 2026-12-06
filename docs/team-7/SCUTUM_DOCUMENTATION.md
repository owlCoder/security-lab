# SCUTUM — Team 7 Technical Documentation

**Project:** Interactive Laboratory Platform — Security Lab
**Team:** Team 7 (SCUTUM)
**Assigned requirements:** IDN-04 (J — core) and IDN-09 (P — extension)
**Version:** 1.1 (working final-documentation revision)
**Reviewed implementation baseline:** `3501bb69`
**Status:** Planned implementations integrated; final acceptance evidence and individual contributions under verification.

## 1. Normative basis and scope

The authoritative source is [PROJECT_SPECIFICATION_OIB.pdf](../spec/PROJECT_SPECIFICATION_OIB.pdf), SHA-256 `9008850d81a0866073ac60fa784a8685f987f141cb052ec00b94acc83647fbc9`, especially §4.1 (printed pp. 6–7), §7 (security and nonfunctional requirements), §7.1 (threats and trust boundaries), and §8 (verification and acceptance). The component documents follow [PROJECT_COMPONENT.md](../templates/PROJECT_COMPONENT.md) and the [KT2 checklist](../CHECKPOINT_2.md).

| Requirement | Level | Minimum acceptance criterion (English translation) |
|---|---|---|
| IDN-04 — Password change and account recovery | J | Reset token expires, is single-use and does not reveal account existence. |
| IDN-09 — MFA backup codes | P | Each backup code is usable only once; only its secure fingerprint is stored and use is recorded. |

The team contributes to shared security and operational requirements, but does not own the entire Identity, Access or Audit subsystem. Ordinary login/logout, general MFA policy, account lifecycle and authorization infrastructure are dependencies maintained in cooperation with the responsible teams.

## 2. Component documentation

| Component | Technical reference |
|---|---|
| IDN-04 | [Password change and account recovery](../components/identity/IDN-04.md) |
| IDN-09 | [MFA backup codes](../components/identity/IDN-09.md) |

The component documents include responsibilities, source inventory, logical architecture, data-flow diagrams, security controls, relevant test classes, and run instructions. The [individual Git contribution register](TEAM_CONTRIBUTIONS.md) records available evidence; exact test-method evidence and final demonstrations remain open; the document does not claim formal acceptance before that evidence exists.

## 3. Architecture and data flow

The platform is a modular monolith using ASP.NET Core / C#, React / TypeScript and PostgreSQL. Team 7 functionality enters through the Identity HTTP controllers in `Platform.Api`, implements recovery workflows through contracts in `Platform.Identity`, and uses the Identity persistence layer and shared session, authorization and audit facilities. The SMTP delivery adapter constitutes an external trust boundary for IDN-04. All credential validation, authorization, expiry and state changes must be server-side.

### Existing overview diagrams (v1.0)

![SCUTUM architecture overview](diagrams/SCUTUM_ARCHITECTURE.png)

![SCUTUM data flow overview](diagrams/SCUTUM_DATA_FLOW.png)

These images are retained as historical overview diagrams pending inspection and alignment with the final component boundaries. The current logical component diagrams are in the two linked component documents. Do not treat the older images as verified as-built diagrams until the KT2 diagram review is complete.

## 4. Reviewed implementation details

| Property | IDN-04 | IDN-09 |
|---|---|---|
| Random bytes per credential | 32 | 16 |
| Representation | 43-character unpadded Base64URL token | Four groups of eight hexadecimal characters |
| Stored fingerprint | SHA-256, 64 uppercase hex characters | SHA-256 of uppercase-normalized code, 64 uppercase hex characters |
| Lifecycle | 30-minute token lifetime; conditional single-use consumption in completion transaction | Ten codes per generated set; maximum thirty generation attempts; single-use consumption or revocation |
| Persistence | `identity.password_reset_tokens` | `identity.backup_codes` |
| DB integrity | Four CHECK constraints; unique token hash | Six CHECK constraints; unique account/hash pair |

The generators use .NET cryptographic APIs; no custom cryptographic primitive is implemented. Raw recovery credentials are handled only as needed for delivery or validation, never as a database column in the reviewed recovery models. Avoid including credentials, hashes, passwords, session tokens or actual student data in published logs, audit evidence and demonstrations.

## 5. Security and shared integration obligations

The component threat-control-test-evidence tables implement the structure required by §7.1. SEC-01 through SEC-05 are particularly relevant to recovery endpoints. SEC-07 and applicable shared data-handling obligations also require verification. Shared operational requirements OPS-01 through OPS-10 must be assessed with explicit ownership and evidence; system-wide backup/restore, performance and health checks are not automatically proven by Identity regression tests. Cross-module obligations are not claimed as Team 7's independent completed features.

Review must cover public reset response indistinguishability, expired/reused recovery credentials, hash-only persistence, unauthorized access, rate limiting, input validation, session/CSRF behavior, audit evidence, concurrency, safe failure behavior and migration compatibility. Refer to the component documents for detailed evidence candidates.

## 6. Integration and migration record

Known IDN-04 integration includes PRs #96, #108, #119, #481, #496, #499, #502, #576 and #589; see the contribution register for evidence and attribution limits. Known merged IDN-09 work includes API access (#612), audit integration (#616), domain validation (#617), persistence validation (#618), and database integrity (#619). PR #619 merged at `2ae9d56e`. This is a partial record; do not infer personal attribution or completeness from the list alone.

Relevant Identity migrations:

- `20261204202407_AddPasswordResetTokens`
- `20261205142803_AddMfaBackupCodes`
- `20261206042816_HardenMfaBackupCodeConstraints`

The final review must confirm the current model snapshot, actual migration application on a clean disposable database, upgrade compatibility and any required rollback procedure. Existing inconsistent historical rows must not be silently removed to make constraints pass.

## 7. Test evidence and KT2 acceptance

Prior recorded results are retained with their scope, not aggregated as independent new test cases:

| Evidence | Result | Scope |
|---|---|---|
| Earlier Audit project run (v1.0 historical record) | 211 passed, 0 failed, 17 skipped (228 discovered) | Historical development result; skipped cases were not executed |
| Identity regression before Pavle's rebase | 1512 passed, 0 failed, 0 skipped | Earlier feature working tree |
| Identity filtered regression after rebase, 2026-12-06 | 1528 passed, 0 failed, 0 skipped | `14cb74fb`, pre-final-main verification |
| ACC-06 local CI investigation | Three complete runs of 63/63 passed | Two runs at `9e15bb2a`, one at `14cb74fb`; separate Team 21 scope, not IDN acceptance evidence |

The final evidence register must record requirement ID, preconditions, action, expected result, test name, execution date, code revision and actual outcome (§8.1). The complete solution build and automated test runs, dependency direction review, compatibility checks and clean setup with synthetic data are required by §8.2. A passing filtered regression does not substitute for these checks.

## 8. Run and demonstration prerequisites

Use [DEVELOPMENT.md](../DEVELOPMENT.md) and the checked-in configuration. Keep all real secrets outside Git; use disposable PostgreSQL databases and synthetic accounts. Restore and build from the repository root:

```powershell
dotnet restore backend/SecurityLab.slnx
dotnet build backend/SecurityLab.slnx --no-restore
dotnet test backend/Platform.Identity.Tests/Platform.Identity.Tests.csproj --no-restore
```

The targeted commands are listed in each component document. The reviewed frontend package declares `npm run build` (TypeScript checking plus Vite) and `npm test` (Vitest); it has no standalone lint or typecheck script. Verify installation prerequisites and the exact local startup, SMTP and MFA demonstration steps before issuing the final KT2 runbook. Production SMTP delivery, browser end-to-end behavior and the complete latest-main regression are not certified by this document.

## 9. Individual contribution and open acceptance work

Each student must be able to explain their code, architecture, data flows, tests and individual contribution at KT2. Record the actual Git commits/PRs and assigned responsibilities; do not fabricate student names, IDs or test results. The [team register](TEAM_CONTRIBUTIONS.md) records confirmed commit metadata, with remaining individual evidence explicitly marked for confirmation.

Open verification: authenticated password-change, generation store audit, frontend and middleware review; final diagram alignment; requirement-to-test traceability; individual contribution evidence; complete backend and frontend testing; migrations; demo flows for authenticated password change, account recovery and MFA backup codes; final documentation review. Formal acceptance remains pending until these are supported by executable evidence.
