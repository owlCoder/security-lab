# Komponenta: ASN-04 i ASN-06, Celina 5 — Audit i API

**Tim:** 15
**Celina:** 5 (audit adapter i kontroleri koji izlažu use-case-ove)
**Zahtevi specifikacije:** ASN-04, ASN-06. Oslanja se na ACC-05, AUD-01, AUD-03, AUD-04, ATT-01, SEC-01, SEC-03, OPS-08, OPS-09.

## Odgovornosti i granice

- **Moj deo (član 5):** HTTP kontroleri za dva use-case-a, ACC-05 akcije i politike za njih, subjekat iz sesije, audit adapter (`IDeadlineExtensionAuditWriter` i `IAssignmentAuditWriter`) prema centralnom `IAuditWriter`, validacija ulaza na granici API-ja, registracija portova i granica `ExternalCall` (Result Pattern).
- **Dopunjeno kod saradnika iz Tima 15** (da bi deo radio od kraja do kraja):
  - član 4 je svoj deo isporučio u `Modules/AssignmentsAccess` (`AccessStartAttemptAuthorization`: aktivan nalog i aktivan student kursa; `AccessDeadlineExtensionAuthorization`: `assignment.manage` kroz `IAccessDecision`, samo nastavnik kursa). `AddAssignmentCommands` bez `AddAssignmentsAccess` sve odbija (`DenyAll*`);
  - član 1: `IAttemptStore` vraća `Result<Guid, AttemptStoreError>`; PostgreSQL skladišta bez `throw`; Development skladište rokova sada čuva rokove u memoriji uz D3 (audit zapis pre čuvanja roka);
  - član 2: `StartAttemptService` vraća `Result<Guid, StartAttemptError>` i poštuje individualni rok studenta (ASN-06) pri startu;
  - član 3: `ExtendDeadlineService` čita dodelu, članstvo i rok kao `Result`.
- **Izmenjeno kod drugih timova, uz dozvolu:** Tim 16 (`GuardedStartAttemptService` mapira `Result` u kod razloga; njihovi testovi i lažnjaci), Tim 21 (`AssignmentGroupIntegrationTests` i lažnjak skladišta).
- **Nije moj deo:** Audit modul i katalog (Tim 12), provera preduslova (Tim 16), vidljivost dodele (Tim 13), članstvo (ACC-02).

## Result Pattern (bez izuzetaka)

Svaki očekivani ishod putuje kao vrednost: `Result<TValue, TError>` (`Success` / `Failure`), `DeadlineSaveOutcome` ili kod razloga. Kod Tima 15 na putu ASN-04 i ASN-06 ne baca izuzetke i ne hvata ih. Biblioteke (Npgsql, System.Text.Json, logger) i moduli drugih timova i dalje mogu da bace; to se hvata na **jednom** mestu, `ExternalCall` (`Platform.Assignments.Domain.Results`), i odmah postaje `Failure(Unavailable)`, pa API odgovara `503` umesto `500`. Otkazan zahtev (`OperationCanceledException`) nije ishod i ne pretvara se u vrednost.

| Port | Ishod kao vrednost |
|-|-|
| `IAssignmentRepository.TryGetByIdAsync` | `Success(null)` = nema dodele, `Failure(Unavailable)` = skladište ne odgovara |
| `IAttemptStore.TryStartAsync` | `Success(attemptId)`, `Failure(LimitReached / InvalidRequest / Unavailable)` |
| `IDeadlineExtensionStore.TryGetAsync` / `SaveAsync` | `Result<StudentDeadlineOverride?, ExternalCallError>` / `Saved, Conflict, Failed` |
| `StartAttemptService` | `Result<Guid, StartAttemptError>`: `Forbidden, NotAvailable, AttemptLimitReached, StorageUnavailable` |
| `ExtendDeadlineService` | `Result<StudentDeadlineOverride, ExtendDeadlineError>` |

## API

| Metoda i putanja | Use-case | Ulaz | Odgovori |
|-|-|-|-|
| `POST /api/assignments/{id}/attempts` | ASN-04 | cookie sesije, `X-CSRF-TOKEN`, `Idempotency-Key` (GUID). Telo se ne čita. | `201 {attemptId, assignmentId}`; `400 invalid_input`; `401`; `403 access_denied` (nepostojeća i zabranjena dodela isto); `409 prerequisite_not_met` (ASN-07); `409 attempt_limit_reached`; `409 assignment_unavailable` (i posle individualnog roka); `503 assignments_unavailable` |
| `POST /api/assignments/{id}/deadline-extensions` | ASN-06 | cookie, `X-CSRF-TOKEN`, JSON `{studentId, newDueAtUtc}`; rok obavezno sa zonom (`Z` ili `±hh:mm`); nepoznata polja (`actorId`, `courseId`...) se odbijaju | `200 {assignmentId, studentId, dueAtUtc, previousDueAtUtc, extendedAtUtc}`; `400 invalid_input / invalid_student / invalid_deadline`; `401`; `403 access_denied`; `409 extension_rejected`; `503` |

Svi odgovori imaju `Cache-Control: no-store`. Nevalidan ID u putanji daje `404` (rutiranje, ograničenje `{id:guid}`).

## Dijagram arhitekture

![Arhitektura](ASN-04-ASN-06-audit-api/ASN-04-ASN-06_Arhitektura.png)

Izvor: [ASN-04-ASN-06_Arhitektura.dot](ASN-04-ASN-06-audit-api/ASN-04-ASN-06_Arhitektura.dot) (Graphviz), vektorski: `.svg`.

```mermaid
flowchart TB
  CLIENT[Klijent] --> PIPE[Correlation, CSRF, Access ACC-05]
  PIPE --> AC[AssignmentAttemptsController]
  PIPE --> DC[DeadlineExtensionsController]
  AC --> G[GuardedStartAttemptService - Tim 16, ASN-07]
  G --> SA[StartAttemptService - clan 2, Result]
  DC --> ED[ExtendDeadlineService - clan 3, Result]
  AC --> AW[AssignmentAuditWriter]
  DC --> AW
  ED -->|Denied / Failure| AW
  AW --> AUD[IAuditWriter - Tim 12]
  AW --> LOG[Bezbednosni log]
  SA --> PORTS[Portovi - clanovi 1 i 4, Result]
  ED --> PORTS
  PORTS --> PG[(PostgreSQL ili Development u memoriji)]
  SA -.-> EC[ExternalCall - jedina granica za tudje izuzetke]
  ED -.-> EC
```

## Dijagram toka podataka (DFD)

![DFD](ASN-04-ASN-06-audit-api/ASN-04-ASN-06_DFD.png)

Izvor: [ASN-04-ASN-06_DFD.dot](ASN-04-ASN-06-audit-api/ASN-04-ASN-06_DFD.dot).

Klijent nikada ne šalje pouzdanu ulogu, članstvo, kurs, broj pokušaja, aktera ni trenutno vreme. Akter je subjekat sesije (`AssignmentRequestActor`), kurs se čita iz sačuvane dodele, vreme daje `TimeProvider` na serveru, a korelacioni ID `ICorrelationContext`.

## Audit

`AssignmentAuditWriter` beleži **akter, radnju, vreme, ishod, korelacioni ID**, ID dodele, kursa i studenta, raniji i novi rok i reason code. Nikad ne beleži telo zahteva, token, cookie, odgovore ni slobodan tekst; reason code koji ne odgovara formatu `^[a-z][a-z0-9_]{0,31}$` se ne upisuje.

| Ishod | Bezbednosni log | Centralni Audit (Tim 12 katalog, schema v1) |
|-|-|-|
| Success, ASN-04 | da (Information) | `assignment.attempt.started`, resurs `Attempt` (UUID novog pokušaja) |
| Success, ASN-06 | da (Information) | `assignment.deadline.extended`, upisuje ga `IDeadlineExtensionStore.SaveAsync` preko `ITransactionalAuditWriter` u istoj transakciji kao rok (član 1, D3); API ga ne piše drugi put |
| Denied | da (Warning) | samo `access.denied`: `action`, `denialReason=policy_denied`, `policyId` (`asn04.forbidden`, `asn04.attempt_limit`, `asn06.forbidden`), `policyVersion=v1`. Jedan zapis po odbijanju, kako je dogovoreno sa timom 12 |
| Failure | da (Warning) | `assignment.attempt.started` ili `assignment.deadline.extended` sa `reasonCode` iz zatvorenog skupa |

Oba tipa su dodata u katalog u ovom PR-u (tim koji proizvodi događaj dodaje tip, tim 12 radi review): konstante u
`AuditEventTypes`, šeme u `AuditEventCatalog`, tip resursa `Attempt`, testovi validatora u
`Platform.Audit.Tests/AssignmentAuditContractTests.cs` i redovi u `docs/components/audit/CONTRACTS.md`.
Kurs je uvek GUID kursa platforme iz sačuvane dodele: ako ga nema, ništa se ne izmišlja, centralni zapis se ne
šalje, a adapter podiže alarm. Neuspeh audit upisa nikad ne menja odluku: zabrana ostaje zabrana.

## Bezbednosni zahtevi

- Serverska provera pristupa: centralni ACC-05 middleware traži aktivnu sesiju; odluka po dodeli i kursu je u use-case-ovima preko portova člana 4 (student kursa za start, nastavnik kursa za produženje). Izvor članstva koji ne odgovori znači odbijanje.
- Nepostojeća i zabranjena dodela daju isti odgovor `403 access_denied` (nema pogađanja ID-jeva).
- CSRF (SEC-03) za svaki POST sa cookie sesijom.
- ATT-01: `Idempotency-Key` je obavezan; isti ključ vraća isti pokušaj.
- OPS-09: rok bez vremenske zone se odbija.
- Telo zahteva najviše 4 KB, samo `application/json`, samo poznata polja.

## Dokaz rada

- **Novi fajlovi:** `backend/Platform.Api/Controllers/Assignments/AssignmentAttemptsController.cs`, `DeadlineExtensionsController.cs`; `backend/Platform.Api/Modules/Assignments/Commands/` (`AssignmentCommandAccess.cs`, `AssignmentAuditWriter.cs`, `AssignmentCommandContracts.cs`, `AssignmentCommandsModule.cs`, `FailClosedAssignmentPorts.cs`, `AssignmentAuditDrafts.cs`); testovi `backend/Platform.Tests/Assignments/AssignmentAuditWriterTests.cs`, `AssignmentCommandsHttpTests.cs`, `AssignmentCommandsCompositionTests.cs`, `backend/Platform.Audit.Tests/AssignmentAuditContractTests.cs`; ovaj dokument i dijagrami.
- **Izmenjeni fajlovi:** `backend/Platform.Api/Program.cs` (poziv `AddAssignmentCommands()` posle `AddAssignments`); `backend/Platform.Assignments/Application/StartAttemptService.cs` (dve konstante); Audit katalog (uz review tima 12): `AuditEventTypes.cs`, `AuditResourceRef.cs` (`Attempt`), `AuditEventCatalog.cs`, `Platform.Audit.Tests/AuditDraftExamples.cs`, `docs/components/audit/CONTRACTS.md`, `docs/contracts/ASN-06-contracts.md`.
- **Pokretanje:** `dotnet build backend/SecurityLab.slnx --configuration Release`, zatim `dotnet test backend/SecurityLab.slnx --configuration Release --no-build`.
- **Testovi (NUnit):** audit adapter (centralni `access.denied`, polja loga, bez tajni, kvar Audita, prihvatanje u pravom katalogu); HTTP kroz pravi pipeline (201, limit 409 bez novog pokušaja, idempotentnost, ID iz tela ignorisan, 401/403/404/400/409, CSRF, samo nastavnik kursa produžava, `actorId` u telu odbijen, produženje važi samo za jednog studenta); kompozicija hosta (fail-closed portovi, tačno jedna Access akcija po ruti, samo POST).

## Novo u ovoj verziji (Production Ports + Result Pattern)

- Testovi: `AssignmentCommandPortsTests.cs` (autorizacija produženja, Development skladišta, `ExternalCall`); dopunjeni `StartAttemptServiceTests.cs` (individualni rok, skladište koje ne odgovara), `AssignmentCommandsHttpTests.cs` (503 kao vrednost, ASN-04 + ASN-06 od kraja do kraja), `StelaAssignmentStoragePostgresTests.cs` (neispravan ulaz i pala baza su vrednosti).
- Bez `ConnectionStrings:Assignments`: Development radi u memoriji, ostala okruženja odgovaraju 503. Sa njom: PostgreSQL (član 1).

## Preostalo

- `PostgresAssignmentRepository.AddAsync/UpdateAsync` i dalje bacaju (duplikat, nepostojeća dodela); nisu na putu ASN-04/ASN-06, a promena traži izmenu `IAssignmentRepository` koju koriste Tim 13 i Tim 16.
- Izuzeci iz koda drugih timova (provera preduslova Tima 16, vidljivost Tima 13) prolaze kroz `GuardedStartAttemptService` kao i ranije (500); to je njihov kod.
