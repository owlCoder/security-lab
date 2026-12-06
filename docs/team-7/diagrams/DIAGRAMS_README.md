# SCUTUM — Team 7 diagrams

Baseline: `3501bb69` (includes IDN-09 PR #619). Four diagrams: component architecture and level-1 DFD for each assigned requirement. SVG is the preferred scalable version; PNG is a convenient preview; DOT is editable Graphviz source.

Place the files in `docs/team-7/diagrams/`. The architecture diagrams group observed source files by responsibility, including models, ports/interfaces, implementation, persistence, schema artifacts and tests. The DFDs intentionally show data and trust boundaries rather than every C# file.

The inventory below is taken from the supplied `git ls-tree` output and additional password-change test listing. It is not a complete repository-wide enumeration: shared middleware, password-change implementation files, reset frontend and DI registrations were not fully enumerated at the baseline. Password-change internals are represented as a logical boundary, not a verified transaction or audit guarantee. Generation audit path is shown at the store boundary. The previously reviewed EfBackupCodeStore writes a generated event and, when prior unused rows are revoked, a revoked event in the same transaction; verify that wiring against current main before claiming final acceptance. Repeated E1 symbols in the DFD denote the same external user, not separate users. Tests listed are source inventory, not a fresh execution result.

## Markdown links

In `docs/components/identity/IDN-04.md`:

```markdown
![IDN-04 component architecture](../../team-7/diagrams/IDN-04_ARCHITECTURE.svg)

![IDN-04 data flow diagram](../../team-7/diagrams/IDN-04_DATA_FLOW.svg)
```

In `docs/components/identity/IDN-09.md`:

```markdown
![IDN-09 component architecture](../../team-7/diagrams/IDN-09_ARCHITECTURE.svg)

![IDN-09 data flow diagram](../../team-7/diagrams/IDN-09_DATA_FLOW.svg)
```

## Source inventory by module

### IDN-04

- `backend/Platform.Api/Contracts/Identity/PasswordResetCompletionRequest.cs`
- `backend/Platform.Api/Contracts/Identity/PasswordResetRequest.cs`
- `backend/Platform.Api/Security/IdentityAccess/PasswordResetAccessPolicy.cs`
- `backend/Platform.Identity.Tests/Helpers/PasswordResetCompletionConcurrencyTestData.cs`
- `backend/Platform.Identity.Tests/Helpers/PasswordResetTokenDatabaseTestData.cs`
- `backend/Platform.Identity.Tests/Helpers/PasswordResetTokenTestData.cs`
- `backend/Platform.Identity.Tests/Integration/Login/PasswordResetLoginConcurrencyIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Integration/PasswordReset/PasswordResetApiIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Credentials/EfPasswordChangeStoreTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Credentials/PasswordChangeConcurrencyTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Credentials/PasswordChangeDependencySecurityTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Credentials/PasswordChangeIntegrationTestBase.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Credentials/PasswordChangeIsolationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Credentials/PasswordChangeSecurityIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Credentials/PasswordChangeSessionSecurityTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/EfPasswordResetAccountReaderTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/EfPasswordResetCompletionStoreTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/EfPasswordResetRecipientReaderTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/EfPasswordResetTokenStoreTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetCompletionConcurrencyTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetCompletionIntegrationTestBase.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetCompletionIsolationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetCompletionTransactionTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetCompletionWorkflowTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetLinkConfigurationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetLinkSenderRegistrationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetRequestWorkflowIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetTokenConfigurationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/PasswordReset/PasswordResetTokenIssuerIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Models/PasswordReset/PasswordResetCompletionResultTests.cs`
- `backend/Platform.Identity.Tests/Models/PasswordReset/PasswordResetLinkDeliveryResultTests.cs`
- `backend/Platform.Identity.Tests/Models/PasswordReset/PasswordResetMailDeliveryResultTests.cs`
- `backend/Platform.Identity.Tests/Models/PasswordReset/PasswordResetTokenTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetCompletionServiceTestBase.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetCompletionServiceTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetRedemptionServiceTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetRequestQueueExpirationTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetRequestQueueTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetRequestServiceTestBase.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetRequestServiceTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetRequestWorkerTestBase.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetRequestWorkerTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetTokenIssuerTestBase.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/PasswordResetTokenIssuerTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/ResetTokenGeneratorTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/SmtpPasswordResetLinkSenderTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/SmtpPasswordResetMailTransportTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/SmtpPasswordResetStartTlsIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Services/PasswordReset/SmtpPasswordResetTlsAuthenticationTests.cs`
- `backend/Platform.Identity/Enums/PasswordReset/PasswordResetCompletionOutcome.cs`
- `backend/Platform.Identity/Enums/PasswordReset/PasswordResetLinkDeliveryOutcome.cs`
- `backend/Platform.Identity/Enums/PasswordReset/PasswordResetMailDeliveryOutcome.cs`
- `backend/Platform.Identity/Helpers/PasswordReset/PasswordResetCompletionHashValidator.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetAccountReader.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetCompletionService.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetCompletionStore.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetLinkSender.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetMailTransport.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetRecipientReader.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetRedemptionService.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetRequestQueue.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetRequestService.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetTokenConsumption.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetTokenHasher.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetTokenIssuer.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IPasswordResetTokenStore.cs`
- `backend/Platform.Identity/Interfaces/PasswordReset/IResetTokenGenerator.cs`
- `backend/Platform.Identity/Migrations/20261204202407_AddPasswordResetTokens.Designer.cs`
- `backend/Platform.Identity/Migrations/20261204202407_AddPasswordResetTokens.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetCompletionResult.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetLinkDeliveryResult.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetMailDeliveryResult.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetQueuedRequest.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetRecipient.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetRedemptionResult.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetRequestResult.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetToken.cs`
- `backend/Platform.Identity/Models/PasswordReset/PasswordResetTokenState.cs`
- `backend/Platform.Identity/Options/PasswordReset/PasswordResetLinkOptions.cs`
- `backend/Platform.Identity/Options/PasswordReset/PasswordResetSmtpOptions.cs`
- `backend/Platform.Identity/Persistence/Configurations/PasswordResetTokenConfiguration.cs`
- `backend/Platform.Identity/Persistence/PasswordReset/EfPasswordResetAccountReader.cs`
- `backend/Platform.Identity/Persistence/PasswordReset/EfPasswordResetCompletionStore.cs`
- `backend/Platform.Identity/Persistence/PasswordReset/EfPasswordResetRecipientReader.cs`
- `backend/Platform.Identity/Persistence/PasswordReset/EfPasswordResetTokenStore.cs`
- `backend/Platform.Identity/Services/PasswordReset/PasswordResetCompletionService.cs`
- `backend/Platform.Identity/Services/PasswordReset/PasswordResetRedemptionService.cs`
- `backend/Platform.Identity/Services/PasswordReset/PasswordResetRequestQueue.cs`
- `backend/Platform.Identity/Services/PasswordReset/PasswordResetRequestService.cs`
- `backend/Platform.Identity/Services/PasswordReset/PasswordResetRequestWorker.cs`
- `backend/Platform.Identity/Services/PasswordReset/PasswordResetTokenIssuer.cs`
- `backend/Platform.Identity/Services/PasswordReset/ResetTokenGenerator.cs`
- `backend/Platform.Identity/Services/PasswordReset/SmtpPasswordResetLinkSender.cs`
- `backend/Platform.Identity/Services/PasswordReset/SmtpPasswordResetMailTransport.cs`

### IDN-09

- `backend/Platform.Api/Contracts/Identity/BackupCodeGenerationRequest.cs`
- `backend/Platform.Api/Contracts/Identity/BackupCodeGenerationResponse.cs`
- `backend/Platform.Api/Controllers/Identity/BackupCodesController.cs`
- `backend/Platform.Api/Modules/Identity/RateLimiting/BackupCodeGenerationAccountRateLimiter.cs`
- `backend/Platform.Api/Security/IdentityAccess/BackupCodeAccessPolicy.cs`
- `backend/Platform.Audit/Application/MfaBackupCodeAuditService.cs`
- `backend/Platform.Audit/Contracts/IMfaBackupCodeAuditService.cs`
- `backend/Platform.Identity.Tests/BackupCodeRecordTests.cs`
- `backend/Platform.Identity.Tests/Contracts/Mfa/BackupCodeGenerationContractTests.cs`
- `backend/Platform.Identity.Tests/Helpers/BackupCodeConcurrencyTestData.cs`
- `backend/Platform.Identity.Tests/Integration/Mfa/AuthenticatedBackupCodeGenerationIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Mfa/BackupCodeMfaVerificationIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Mfa/BackupCodesHttpIntegrationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Mfa/BackupCodeConcurrencyTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Mfa/BackupCodeStorageEntryConfigurationTests.cs`
- `backend/Platform.Identity.Tests/Integration/Persistence/Mfa/EfBackupCodeStoreTests.cs`
- `backend/Platform.Identity.Tests/Services/BackupCodeGeneratorSecurityTests.cs`
- `backend/Platform.Identity.Tests/Services/BackupCodeGeneratorTests.cs`
- `backend/Platform.Identity.Tests/Services/Mfa/BackupCodeGenerationServiceTests.cs`
- `backend/Platform.Identity.Tests/Services/Mfa/BackupCodeRedemptionServiceTests.cs`
- `backend/Platform.Identity/Entities/BackupCodeStorageEntry.cs`
- `backend/Platform.Identity/Enums/Mfa/BackupCodeGenerationOutcome.cs`
- `backend/Platform.Identity/Enums/Mfa/BackupCodeRedemptionOutcome.cs`
- `backend/Platform.Identity/Helpers/Mfa/BackupCodeHashValidator.cs`
- `backend/Platform.Identity/Interfaces/IBackupCodeGenerator.cs`
- `backend/Platform.Identity/Interfaces/Mfa/IAuthenticatedBackupCodeGenerationService.cs`
- `backend/Platform.Identity/Interfaces/Mfa/IBackupCodeConsumption.cs`
- `backend/Platform.Identity/Interfaces/Mfa/IBackupCodeGenerationService.cs`
- `backend/Platform.Identity/Interfaces/Mfa/IBackupCodeMfaVerificationService.cs`
- `backend/Platform.Identity/Interfaces/Mfa/IBackupCodeRedemptionService.cs`
- `backend/Platform.Identity/Interfaces/Mfa/IBackupCodeStore.cs`
- `backend/Platform.Identity/Migrations/20261205142803_AddMfaBackupCodes.Designer.cs`
- `backend/Platform.Identity/Migrations/20261205142803_AddMfaBackupCodes.cs`
- `backend/Platform.Identity/Migrations/20261206042816_HardenMfaBackupCodeConstraints.Designer.cs`
- `backend/Platform.Identity/Migrations/20261206042816_HardenMfaBackupCodeConstraints.cs`
- `backend/Platform.Identity/Models/BackupCodeRecord.cs`
- `backend/Platform.Identity/Models/Mfa/BackupCodeGenerationResult.cs`
- `backend/Platform.Identity/Models/Mfa/BackupCodeLookupResult.cs`
- `backend/Platform.Identity/Models/Mfa/BackupCodeRedemptionResult.cs`
- `backend/Platform.Identity/Persistence/Configurations/BackupCodeStorageEntryConfiguration.cs`
- `backend/Platform.Identity/Persistence/Mfa/EfBackupCodeStore.cs`
- `backend/Platform.Identity/Services/BackupCodeGenerator.cs`
- `backend/Platform.Identity/Services/Mfa/AuthenticatedBackupCodeGenerationService.cs`
- `backend/Platform.Identity/Services/Mfa/BackupCodeGenerationService.cs`
- `backend/Platform.Identity/Services/Mfa/BackupCodeMfaVerificationService.cs`
- `backend/Platform.Identity/Services/Mfa/BackupCodeRedemptionService.cs`
- `frontend/src/api/backupCodes.test.ts`
- `frontend/src/api/backupCodes.ts`
- `frontend/src/components/mfa/BackupCodeVerificationForm.tsx`
- `frontend/src/components/mfa/BackupCodesIntegration.test.tsx`
- `frontend/src/components/mfa/BackupCodesPanel.tsx`
- `frontend/src/components/mfa/backupCodeMessages.ts`

Additional observed shared entry points: `backend/Platform.Api/Controllers/Identity/PasswordController.cs`, `backend/Platform.Identity/Services/Audit/IdentityAuditProducer.cs`, `PlatformIdentityDbContextModelSnapshot.cs`.
