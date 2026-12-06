# SCUTUM — Team 7 contribution evidence

**Baseline:** `3501bb69` (main reviewed on 2026-12-06).
**Scope:** IDN-04 and IDN-09.

This register distinguishes commit author metadata from branch names and merge authors. Git metadata establishes what the repository records, not independent confirmation of personal identity, individual effort or student enrollment. The team must confirm real names, student IDs and component ownership for KT2; no student IDs are invented.

## IDN-04: implementation commits

| Recorded author | Commit | Recorded contribution |
|---|---|---|
| Djordje Tesic | `43dc0d15` | Password reset token model and tests (#96) |
| Teodora Savić | `55be4870` | Secure reset token generator and tests (#108) |
| dimitrijeninkovic | `c5a7e243` | Secure password change service (#119) |
| EasyMoneySplash | `3abd7788`, `06bb236d` | Feature directory and namespace organization |
| BejatTijana | `598cf95e` | Token generation and hashing hardening |
| denisoracic | `2bff7a0f` | Secure SMTP transport |
| milosevicjovana2004-svg | `3373509d` | Secure reset link delivery |
| curovicn | `0dcd0a22` | Secure reset token issuance |
| milansusnjar464-lab | `cf66dfa9` | Secure reset request processing |
| EasyMoneySplash | `d06a252b` | Atomic password reset completion |

## IDN-04: merged PR evidence

| PR | Merge commit | Branch recorded in merge subject |
|---|---|---|
| #481 | `a31cdbf0` | `feature/idn04-final` |
| #496 | `72fc80b1` | `feature/idn04-reset-token-generator-bejattijana` |
| #499 | `e89e58f5` | `feature/idn04-reset-token-persistence` |
| #502 | `502f96b2` | `feature/idn04-reset-token-ef-migration-pavlekr` |
| #576 | `02e10adc` | `feature/idn04-password-api-access-djukica111` |
| #589 | `d84a87fc` | `feature/idn04-final-integration-easymoneysplash` |

## IDN-09: implementation and integration evidence

| Recorded author or evidence | Commit | Recorded contribution |
|---|---|---|
| Milan5 | `29db660d` | Backup MFA code domain model and tests (#161); identity mapping to team member not confirmed |
| EasyMoneySplash | `e4bcd8bb`, `cfdb6766` | Generation and redemption services; handling cryptographic failures |
| PR #544 | `e7b29332` (merge) | Core implementation |
| BejatTijana | `7ed7cea2` | Secure backup-code MFA verification |
| milosevicjovana2004-svg | `3bc834be` | Authenticated MFA backup-code generation |
| PR #612 | `038e2d2c` (merge) | API access integration |
| curovicn | `a3f791f0` | Secure MFA backup-code audit integration (#616) |
| PR #617 | `51502fb2` (implementation) | Domain validation hardening |
| PR #618 | `e73570c4` (implementation) | Persistence validation hardening |
| PR #619 | `14cb74fb` (implementation), `2ae9d56e` (merge) | Database integrity constraints and tests |

The path-specific history obtained so far is not exhaustive. Inspect the actual commits for tests, frontend, domain, persistence, migrations and audit contracts before finalizing individual attribution. Do not count merge authors as the authors of all implementation code.

## KT2 individual demonstration checklist

Each student confirms their name/student ID, assigned responsibility, exact files, commits/PRs, component architecture and DFD edges, positive and negative tests, demo steps and remaining limitations. The team lead verifies this record with the members before submission. Record actual test results in the final test evidence register; passing branch-level tests must not be relabeled as final-main evidence.
