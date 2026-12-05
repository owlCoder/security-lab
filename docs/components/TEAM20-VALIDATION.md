# Tim 20 — lokalna provera spremnosti

Datum: 5. 12. 2026. Osnova: `origin/main` `1b806eed`; lokalna grana
`fix/team20-demo-readiness`. Rezultati su izvršeni nad ovom osnovom i lokalnim
dopunama izbora preduslova, seed alata i dokumentacije. Nisu novi GitHub CI
rezultati i ne predstavljaju proveru celog zajedničkog projekta.

## Izvršene provere

| Skup | Prošlo / ukupno | Preskočeno | Lokalni dokaz |
|---|---:|---:|---|
| Katalog i granice grešaka zavisnosti, Platform.Tests | 58/58 | 0 | `TestResults/team20-pr-catalog/catalog.trx` |
| Metadata i katalog HTTP, Laboratories.Tests (bez zasebne PostgreSQL klase) | 77/77 | 0 | `TestResults/team20-pr-http/http.trx` |
| LAB-06, uključujući 5 PrerequisiteDatabaseTests | 97/97 | 0 | `TestResults/prerequisites-postgres-0a35058cc60d440280d0ab158768b268/prerequisites-postgres.trx` |
| Metadata HTTP sa privremenim PostgreSQL-om | 7/7 | 0 | `TestResults/metadata-4c9dfd0ebe3b4c79a83e2078f9e8e864/metadata.trx` |
| Metadata domen i validator, uključujući enum 999 | 27/27 | 0 | `TestResults/team20-pr-domain/domain.trx` |
| Šest timskih frontend fajlova | 73/73 | 0 | `TestResults/team20-pr-frontend.log` |

Ukupno: **339 izvršenih slučajeva**, bez neuspeha i preskakanja u navedenim
skupovima. Prethodnih 303 pripada prethodnoj proveri i manjem izboru slučajeva;
brojeve ne mešati kao da su isti testni skup. Lokalni TestResults su gitignored
izlazi, pa navedene putanje nisu sadržaj repozitorijuma; na drugom računaru ih
treba ponovo proizvesti. Nisu pregledani svi testovi drugih timova.

Build `backend/SecurityLab.slnx --configuration Release --no-restore`:
0 grešaka, 22 upozorenja u ovoj proveri; upozorenja uključuju postojeće zastarele
testne API-je i nullable upozorenje. Tuđi kod nije menjan da bi se upozorenja uklonila.
Frontend `npm run build` prolazi. Odvojeni seed alat se kompajlira bez grešaka i
upozorenja. Dokazi: `TestResults/team20-pr-build.log`,
`team20-pr-frontend-build.log`, `team20-demo-build.log`.

Seed je izvršen dva puta u istoj novoj testnoj bazi: oba puta tačno 3 laboratorije
i 1 preduslov. Testni kontejner je zatim uklonjen. Eksterni host i nenamenska baza
odbijeni su pre pristupa bazi. Manifest bez tajni:
`TestResults/team20-demo-e84713aeff2446a4b89bf21d85aefb97/manifest.json`.
Seed ne dokazuje izveden browser demo ili povezanu objavu/identitet.

## Ponovljivo pokretanje

Potrebni su .NET 10, Docker Desktop i frontend zavisnosti iz lock fajla. HTTP
testni host mora imati lokalni pristup svom privremenom testnom sertifikatu.
Pri proveri su `ConnectionStrings__Authoring`, `ConnectionStrings__Identity` i
`ConnectionStrings__Audit` bili postavljeni na jedan razmak samo u testnom
procesu, uz čuvanje i vraćanje prethodnih vrednosti, da `.env` ne uključi stvarne
baze. Ne upisivati tajne ili ove zamene u trajnu konfiguraciju projekta.

```powershell
dotnet build backend/SecurityLab.slnx --configuration Release
dotnet test backend/Platform.Tests/Platform.Tests.csproj --configuration Release --no-build --filter '(FullyQualifiedName~Platform.Tests.Catalog)|(FullyQualifiedName~LaboratoryDependencyFailureTests)'
dotnet test backend/Laboratories.Tests/Laboratories.Tests.csproj --configuration Release --no-build --filter '((FullyQualifiedName~LaboratoryMetadata)&(FullyQualifiedName!~LaboratoryMetadataCatalogTests))|((FullyQualifiedName~Catalog)&(FullyQualifiedName!~LaboratoryMetadataCatalogTests))'
./scripts/test-prerequisites-postgres.ps1 -NoBuild
./scripts/test-metadata-postgres.ps1 -NoBuild
dotnet test backend/Platform.LabMetadata.Tests/Platform.LabMetadata.Tests.csproj --configuration Release --no-build
./scripts/seed-team20-demo.ps1 -VerifyRepeat -CleanUp
```

U `frontend`:

```powershell
npm ci
npm test -- src/components/labs/TeacherMetadataForm.test.tsx src/components/catalog/LabCatalog.test.tsx src/__tests__/prerequisites.test.tsx src/__tests__/prerequisitesApi.test.ts src/__tests__/studentPrerequisites.test.tsx src/__tests__/studentPrerequisitesServer.test.tsx
npm run build
```

## Preostale granice

- Stvarni završeci, ASN-04 poziv provere i stvarni HTTP test odbijenog pokretanja
  čekaju integraciju sa timom 15. Test `/access` nije dokaz zaštite pokretanja.
- Seed priprema samo namensku bazu; spoljni IDN, članstvo i objave nisu automatski
  pripremljeni. Ceo ručni demo i postupak §5.1 nisu proglašeni dokazanim.
- Tabela doprinosa ima proverljive Git tragove; kompletan spisak članova, njihove
  Tapiz veze i pripadnost recenzenata drugim timovima čekaju stvarnu potvrdu.
- Rezultati su lokalne provere pre slanja PR-a. Status nove recenzije i CI proveriti
  na samom PR-u; ovaj dokument ih ne potvrđuje. Ne menjati
  istorijske evidencije kao da su nova odobrenja postojala pre starog merge-a.
- Ovu dopunu je AI asistent pomogao da se analizira, implementira, testira i
  dokumentuje. Student ostaje odgovoran za pregled i samostalno obrazlaganje;
  dokument ne potvrđuje da je odbrana uvežbana.
