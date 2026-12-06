# Demonstracija — Lukin dio REV-05 / IDN-05

**Autor:** Luka Kukić · Tim 4

**Uputstvo pregledano:** 6.12.2026, osnova `main` commit `2ae9d56e`.

Demonstracija prati eksplicitna prava i Audit integraciju. Status zajedničkih
operacija je u [KT2-STATUS](KT2-STATUS.md), a prikaz tokova u [DFD-u](DATA-FLOW.md).

## Priprema okruženja i podataka

Komande se izvršavaju iz korijena repozitorijuma. Potreban je .NET SDK za `net10.0`,
a za PostgreSQL integracione testove aktivan Docker sa Linux kontejnerima.

Testcontainers fixture-i sami pripremaju izolovane baze i sintetske korisnike,
sesije, laboratorije i grantove za testne scenarije. Njihovi podaci nisu seed
lokalne baze koju koristi browser. Ne treba kopirati lokalne tajne u repozitorijum.

Za ručno pokretanje API-ja pratiti [zajedničko Development uputstvo](../../DEVELOPMENT.md)
i [pripremu Audit runtime naloga](../../DEVELOPMENT.md#local-audit-database-required-by-identity-login).
Za demonstraciju revizija dodatno moraju postojati:

| Podaci | Zašto su potrebni |
| --- | --- |
| Aktivni autor i pregledavač sa stvarnim sesijama | REV rute ne koriste stari Bearer mock kao zamjenu za Identity. |
| Laboratorija sa poznatim autorom i pouzdanim kursom | Kreiranje ne prihvata izmišljenu pripadnost kursu. |
| Politika objave za taj kurs | Određuje nezavisno odobravanje; odsustvo politike nije dozvola. |
| Eksplicitna prava autora i pregledavača | Uloga ne zamjenjuje course/action grantove. |
| Primijenjene poslovne, permission i Audit migracije | REV promjena i Audit koriste istu fizičku PostgreSQL bazu za zajedničku transakciju. |

Za Development demonstraciju koristiti zajednički [REV seed](../../../README.md)
iz #595: `LabDemo__Enabled=true`, Identity/Laboratories/Audit migracije i
`Seed__DevelopmentPassword` iz lokalnog `.env`. Nastavnici su `teacher@example.com`
i `teacher2@example.com`; potrebna je stvarna cookie prijava i obavezni MFA.
Seed daje četiri revizije i eksplicitna kursna prava. Sintetska istorija objavljene
revizije nema poslovne Audit događaje: AUD-02 dokazati novom stvarnom operacijom
ili HTTP integracionim testom, ne čitanjem tog seed primjera.

Za dodjelu jednog prava koristi se [provision-permission.sql](provision-permission.sql)
sa administrativnim kredencijalima i psql parametrima `user_id`, `course_id`, `action`.
Runtime nalog ne dodjeljuje prava. Konkretni ID-jevi moraju odgovarati pripremljenim
podacima; skripta nije kompletan seed svih timskih modula.

Migracije odgovarajućih konteksta, nakon postavljanja migracionih konekcija:

```powershell
dotnet tool restore
dotnet ef database update --project backend/Platform.Laboratories.Infrastructure --context LaboratoriesDbContext
dotnet ef database update --project backend/Platform.Api --context RevisionSecurityDbContext
dotnet ef database update --project backend/Platform.Audit --context AuditDbContext
```

Za `RevisionSecurityDbContext` koristi se `REVISION_SECURITY_MIGRATION_CONNECTION_STRING`,
a za Audit `AUDIT_MIGRATION_CONNECTION_STRING`; stvarne vrijednosti se ne upisuju u
ovaj dokument. Identity i LAB/Authoring pripremu pratiti prema uputstvima njihovih vlasnika.

## 1. Tehnička uloga nije pravo odobravanja

```powershell
dotnet test backend/Platform.Tests/Platform.Tests.csproj --configuration Release --filter "FullyQualifiedName~RevisionAuthoritativePermissionTests"
```

Pokazati da nedostajuće, opozvano, isteklo i pravo drugog kursa daju Deny, bez
rezervnog prava na osnovu administratorske ili saradničke uloge. Nova odluka
ponovo čita grant. Ova grupa koristi stvarne politike i permission reader uz EF
InMemory; nije dokaz SQL ili HTTP ponašanja.

## 2. REV tok i transakcioni Audit

```powershell
dotnet test backend/Platform.Laboratories.IntegrationTests/Platform.Laboratories.IntegrationTests.csproj --configuration Release --filter "FullyQualifiedName~RevisionHttpWorkflowTests"
```

Pokazati predaju, vraćanje i odobrenje, ID revizije/operacije, serversku korelaciju
i broj objave. Isti idempotentni zahtjev ne pravi novu objavu. Politika kursa
određuje samoodobravanje, uz obavezna eksplicitna prava. Neuspješan Audit upis
poništava poslovnu promjenu i potvrdu operacije.

Ovo su stvarni HTTP/PostgreSQL tokovi. Poslovni servis, domenska pravila i Audit
persistence su timske zavisnosti; njihovo testiranje ne predstavlja isključivo
Lukino autorstvo.

## 3. Login/MFA IP ograničenje i Audit

```powershell
dotnet test backend/Platform.RateLimiting.Tests/Platform.RateLimiting.Tests.csproj --configuration Release
dotnet test backend/Platform.Identity.Tests/Platform.Identity.Tests.csproj --configuration Release --filter "FullyQualifiedName~IdentityAuditIntegrationTests|FullyQualifiedName~MfaLockoutAuditContractTests"
```

Rate-limiting grupa koristi pravi Program pipeline uz testne Identity adaptere.
Identity Audit integraciona grupa provjerava trajni upis u izolovanom PostgreSQL-u;
ugovorni testovi provjeravaju mapiranje i ishode writera.

Pokazati 429 sa `Retry-After` prije provjere lozinke, Anonymous aktera i serversku
korelaciju, bez prepisivanja emaila, lozinke, cookie-ja ili tokena u throttle događaj.
Prijava zaključanog naloga daje `auth.login/Failure` sa `account_locked`, generički
401 i bez nove sesije. To nije garantovan zapis trenutka nastanka blokade.

## 4. Administratorsko otključavanje

```powershell
dotnet test backend/Platform.Identity.Tests/Platform.Identity.Tests.csproj --configuration Release --filter "FullyQualifiedName~AccountUnlockIntegrationTests|FullyQualifiedName~AccountAdministrationDecisionTests"
```

Na ovoj osnovi je spojen [#547](https://github.com/owlCoder/security-lab/pull/547).
Pokazati password-only, MFA-only i obje blokade, provjeru administratora, zabranu
samootključavanja i `account.unlocked/Success` sa `lockoutKind=password/mfa/both`.
Pokazati rollback kada Audit ne uspije i uspješan ispravan TOTP nakon otključavanja.
Otključavanje ne isključuje MFA i ne dodjeljuje prava odobravanja revizije.

## 5. Atomski nastanak blokade i ponovljena isporuka `account.locked`

```powershell
dotnet test backend/Platform.Identity.Tests/Platform.Identity.Tests.csproj --configuration Release --filter "FullyQualifiedName~LockoutAudit"
```

Pokazati oba credential puta i atomsku promjenu naloga/outbox-a, Service kontekst,
serversku korelaciju i iste činjenice pri retry-u. `LockoutAuditOutboxIntegrationTests`
provjerava rollback, lease i konkurenciju. `LockoutAuditDeliveryIntegrationTests`
provjerava stvarni ograničeni Audit writer, oporavak, novu instancu hosta poslije
Recorded bez ack-a, dva dispatchera i automatski worker bez HTTP zahtjeva.
Migraciju i prava pripremiti prema [Identity uputstvu](../identity/IDN-05-lockout-transition-audit.md).
Isključivanje workera ne isključuje čuvanje; nedostupan Audit ne uklanja blokadu.

## Šira provjera i trag rezultata

```powershell
./scripts/audit/test-postgres.ps1
```

Broj prošlih, neuspješnih i preskočenih testova čita se iz konkretnog izvršavanja.
Uz rezultat navesti commit i datum; ciljane grupe se ne dodaju ponovo zbiru pune
kampanje. Logovi i TRX ostaju u git-ignored `TestResults` direktorijumu.

Završna provjera ove dopune: backend 7743 prošlo, 0 palo, 267 preskočeno;
Identity 2269/0/0, Audit 850/0/0, svih 26 novih slučajeva prošlo. Projekti i novi
slučajevi sadržani su u ukupnom zbiru. Detalji i granice su u KT2-STATUS. Prije odbrane treba
probno izvršiti odabranu demonstraciju prema uputstvu, na verziji koja se predaje.
Na odbrani samostalno objasniti politike, Audit mapere, transakciju i ponašanje
pri kvaru. [AI-USAGE](AI-USAGE.md) bilježi pomoć pri pripremi rada.

## Istorijska evidencija — 23.11.2026.

Lokalna Release provjera 23.11.2026, osnova e2c97fe + ovaj paket:

| Grupa | Proslo | Palo | Preskoceno |
| --- | ---: | ---: | ---: |
| Sva REV autorizacija, ukljucujuci 9 novih slucajeva | 109 | 0 | 0 |
| IdentityAuditProducerTests | 11 | 0 | 0 |
| Platform.RateLimiting.Tests | 38 | 0 | 0 |
| Ukupno | 158 | 0 | 0 |

`git diff --check` i provjera svih lokalnih linkova ova cetiri dokumenta prolaze.
Kompilacija je prijavila postojeca CS0618 upozorenja u testovima migracionih
Access markera; novi test nije dodao upozorenja.

Naknadno je pokrenut Docker Desktop i izvrsena kompletna backend skripta:

```powershell
./scripts/audit/test-postgres.ps1
```

Rezultat: **2370 proslo, 0 palo, 70 preskoceno**, od ukupno 2440 testova. Svih
58 Platform.Laboratories.IntegrationTests i svih 441 Platform.Identity.Tests
proslo je bez preskakanja. Skripta je potvrdila obavezne Audit PostgreSQL fixture-e.
Preskoceno je 52 Coursework, 9 LAB persistence, 8 Competencies persistence i jedan
Team21 test, za koje ovaj postupak nema zasebnu konfiguraciju. Nema novog preskakanja
u REV, Identity ili Audit grupama. Ovo je lokalna puna backend kampanja; novi
GitHub CI treba potvrditi na PR-u. Ciljanih 158 testova vec je obuhvaceno punom
kampanjom i ne dodaje se ponovo zbiru.

Lokalni log: TestResults/rev05-audit-kt2-finalization/backend-validation.log;
TRX: TestResults/audit-s09-521703e62a134c8a95cf768e475a70db (oba git-ignored).
Istorijski izvjestaji ostaju vezani za svoje datume i commit-e.

Za individualnu odbranu pokazati RevisionApprovalPolicy, RevisionPermissions,
RevisionAuditEventFactory i IdentityAuditProducer, pa odnos ReviewService
transakcije prema javnom ITransactionalAuditWriter ugovoru.
