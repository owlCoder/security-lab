# PRG-04: Mapiranje laboratorija na kompetencije

**Status:** Implementirani su model, PostgreSQL skladište, autorizovan API i React ekran za izbor i prikaz kompetencija.

**Zahtev iz specifikacije:** PRG-04, nivo P, odeljak 4.10. Minimalni kriterijum prihvatanja: jedna vežba može proveravati više kompetencija.

Jedna laboratorija ima 0..N kompetencija, a ista kompetencija može biti povezana sa više laboratorija. Detaljan HTTP ugovor nalazi se u [PRG-04-mapping.md](PRG-04-mapping.md), a konfiguracija baze i migracija u [PRG-04-storage.md](PRG-04-storage.md).

## Odgovornosti i granice

- `Platform.Competencies` poseduje katalog i veze laboratorija sa kompetencijama.
- `Competency` sadrži stabilan `Id`, naziv i opcioni opis. Početni katalog čine **Kontrola pristupa**, **Analiza bezbednosnih logova** i **Bezbedna konfiguracija**.
- `LaboratoryCompetency` sadrži `LaboratoryId` i `CompetencyId`. Referenca je na trajni identitet laboratorije, bez kopiranja LAB entiteta i bez vezivanja za reviziju ili pokušaj.
- Mapiranje opisuje koje kompetencije laboratorija proverava; ne beleži da ih je student usvojio. LAB oznake, težina i tip ostaju odvojeni metapodaci.
- React ekran omogućava izbor više kompetencija ovlašćenom nastavniku i pregled povezanih kompetencija studentu. Uređivanje kataloga, provera usvojenosti, ocenjivanje i analitika napretka ostaju izvan obima.

## Implementirani ugovori

| Komponenta | Odgovornost |
| --- | --- |
| `CompetenciesPage` | Zaštićena ruta `/laboratories/:laboratoryId/competencies` |
| `LaboratoryCompetencies` | Prikaz veza i izbor iz kataloga prema serverskom `canManage` |
| `frontend/src/api/competencies.ts` | HTTP adapter preko `AuthContext.request`, validacija odgovora i prekid zastarelih zahteva |
| `CompetencyEndpoints` | HTTP ugovor, identitet i bezbedni odgovori |
| `Prg04SessionIdentity` | Aktivna serverska sesija i aktivan nalog |
| `CompetencyCatalogService` | Učitavanje kataloga |
| `CompetencyLinkService` | Čitanje i izmena veza uz prethodnu proveru pristupa |
| `CompetencyLinkAccess` | Provera laboratorije, prava čitanja i mogućnosti izmene |
| `ILaboratoryLookup` / `ICourseMembership` | Čitanje postojeće laboratorije, njenog kursa i članstva |
| `LaboratoryReadAccess` | Zajednička provera članstva i objavljenosti koju koriste LAB-05 i PRG-04 |
| `ILabPublicContentReader` | Potvrda objavljenog sadržaja za studentsko čitanje |
| `CompetencyLinkManagePolicy` / `IAccessDecision` | Posebna ACC radnja za izmene veza |
| `ICompetencyCatalog` | Čitanje postojećeg kataloga |
| `ILaboratoryCompetencyStore` | Čitanje, dodavanje i uklanjanje veza |
| `PostgresLaboratoryCompetencyStore` | EF Core / Npgsql adapter za oba PRG ugovora |

## SOLID i obrazac rezultata

`CompetencyCatalogService` učitava katalog, `CompetencyLinkService` obrađuje veze, a `CompetencyLinkAccess` proverava postojeću laboratoriju i pristup. Zajednički `LaboratoryReadAccess` primenjuje članstvo i objavljenost za LAB-05 i PRG-04. Time su razdvojene odgovornosti servisa (SRP), a zavisnost od laboratorija sužena na `ILaboratoryLookup` (ISP). Tipizirane fabrike kataloga i skladišta prosleđuju se kroz konstruktor; njihovo razrešavanje ostaje u DI registraciji (DIP). Test skladište poštuje validaciju ID-eva i ishode produkcionog ugovora (LSP).

Servisi vraćaju `CompetencyOperationResult`. Kolekcija `Competencies` podrazumevano je prazna, a `LaboratoryTitle` prazan string; neuspeh se određuje statusom. `StorageUnavailable` označava nedostajuće skladište ili neuspeh koji je ono prijavilo, `DependencyUnavailable` neočekivan kvar zavisnosti, a `Canceled` otkazan zahtev. HTTP mapiranje je opisano u [PRG-04-mapping.md](PRG-04-mapping.md#http-ugovor).

Po uzoru na IDN-05 koristi se postojeći `PersistenceOperation`, koji neuspešan završetak asinhrone zavisnosti pretvara u rezultat. To obuhvata i `NullReferenceException` iz zavisnosti. Klijent dobija generičku poruku; trenutni serverski log sadrži poruku i `traceId`, bez izvornog izuzetka. Opcione vrednosti poput odsutnog opisa kompetencije i dalje mogu biti `null` prema svom ugovoru.

## DFD: granica odgovornosti PRG-04

Gornji i donji klijentski čvor predstavljaju isti React ekran. Sve rute prolaze
ACC proveru `prg04.competency.access`, a izmene sa aktivnom sesijom prolaze i CSRF
proveru. Čitanje veza zahteva LAB vidljivost, a izmena zasebno ACC pravo
`prg04.competency.links.manage`.

```mermaid
flowchart TB
  C["React LaboratoryCompetencies<br/>Zahtev klijenta"]
  R["React LaboratoryCompetencies<br/>Odgovor klijentu"]

  subgraph SERVER["Serverska granica poverenja · PRG-04"]
    P0(["P0 · Proveri CSRF za izmene<br/>i centralni ACC pristup"])
    P1(["P1 · Proveri sesiju i nalog u handleru"])
    P2(["P2 · Proveri pristup laboratoriji<br/>CompetencyLinkAccess"])
    P3(["P3 · Čitaj katalog ili obradi veze<br/>CompetencyCatalogService · CompetencyLinkService"])
    P4(["P4 · Pripremi HTTP odgovor"])
    D1[("D1 · prg04.competencies")]
    D2[("D2 · prg04.laboratory_competencies")]

    P0 -->|"Odobren zahtev"| P1
    P1 -->|"Potvrđen identitet i zahtev za katalog"| P3
    P1 -->|"UserId, operacija i ID-evi za veze"| P2
    P2 -->|"Dozvoljeno čitanje i naslov<br/>ili dozvoljena izmena veze"| P3
    P2 -->|"Odbijanje ili neuspeh provere"| P4
    P3 -->|"Katalog, detalji veza ili provera kompetencije"| D1
    D1 -->|"Zapisi kompetencija"| P3
    P3 -->|"ID laboratorije ili par ID-eva veze"| D2
    D2 -->|"Veze ili ishod izmene"| P3
    P3 -->|"Rezultat čitanja ili izmene<br/>sa canManage za čitanje veza"| P4
    P3 -->|"Kvar zavisnosti ili otkazivanje"| P4
  end

  C -->|"Sesijski cookie, metod i putanja<br/>CSRF token za izmene"| P0
  P0 -->|"403 csrf_invalid<br/>ili ACC 401/403 Problem Details"| R
  P1 -->|"401 unauthenticated"| R
  P4 -->|"Katalog, veze sa canManage,<br/>ishod izmene ili bezbedna greška"| R

  style SERVER fill:none,stroke:#64748b,stroke-dasharray:6 4
```

P2 koristi `ILaboratoryLookup` i zajednički `LaboratoryReadAccess`, koji čita
`ICourseMembership`, a za studenta i `ILabPublicContentReader`. Posle čitanja
veza P3 računa `canManage` preko iste ACC politike koja se koristi pri izmeni.

## Arhitektura

```mermaid
flowchart TB
  CLIENT["React LaboratoryCompetencies<br/>AuthContext.request"] --> CSRF["CsrfProtectionMiddleware<br/>provera PUT i DELETE"]
  CSRF --> ENTRY["ACC-05 · RequireAccess<br/>prg04.competency.access"]
  ENTRY --> SUBJECT["CompetencySubjectProvider"]
  SUBJECT --> ID["Prg04SessionIdentity<br/>sesija i aktivan nalog"]
  ENTRY --> EP["CompetencyEndpoints<br/>HTTP mapiranje CompetencyOperationResult"]
  EP --> ID
  EP --> LIST["CompetencyCatalogService"] --> CATALOG["ICompetencyCatalog"]
  EP --> SERVICE["CompetencyLinkService"]
  SERVICE --> ACCESS["CompetencyLinkAccess"]
  ACCESS --> LAB["ILaboratoryLookup<br/>postojanje + sačuvani kurs"]
  ACCESS --> READ["LaboratoryReadAccess<br/>LabOpenPolicy + ICourseMembership"]
  READ --> PUBLIC["Student: ILabPublicContentReader<br/>objavljena laboratorija istog kursa"]
  ACCESS --> EDIT["canManage i izmena: IAccessDecision<br/>CompetencyLinkManagePolicy"]
  EDIT --> OWNER["CompetencyLinkOwnership<br/>ILaboratoryLookup · ICourseMembership"]
  SERVICE --> CATALOG["ICompetencyCatalog"]
  SERVICE --> LINKS["ILaboratoryCompetencyStore"]
  CATALOG --> STORE["PostgresLaboratoryCompetencyStore"]
  LINKS --> STORE
  STORE --> DB[("PostgreSQL / prg04<br/>competencies<br/>laboratory_competencies")]
```

DI registracija prosleđuje tipizirane fabrike kataloga i skladišta. One razrešavaju zavisnosti posle provere pristupa i omogućavaju odgovor `503` kada skladište nije podešeno.

## Tok podataka i prava

1. CSRF middleware proverava izmene sa aktivnom sesijom. Centralni ACC zatim proverava `prg04.competency.access` preko `CompetencySubjectProvider`. Odbijanje u ACC sloju daje `401` ili `403` u formatu Problem Details. ACC i handler razrešavaju identitet preko `Prg04SessionIdentity`. Kada handler odbije zahtev zbog neuspele provere identiteta, vraća `401` sa `{ "error": "unauthenticated" }`.
2. Katalog se čita za prijavljenog korisnika. Za operacije nad vezama servis prvo učitava laboratoriju i njen sačuvani `CourseId`; ne prihvata kurs iz zahteva.
3. Za čitanje se primenjuju postojeća LAB pravila konteksta. Student dodatno može čitati veze samo ako laboratorija nije arhivirana i `ILabPublicContentReader` vrati objavljen sadržaj sa istim ID-em laboratorije i kursa. Nastavnik koji je autor zadržava pristup i nacrtima. Za izmenu je potrebna posebna ACC radnja: pozivalac mora biti autor laboratorije i nastavnik njenog kursa. Pravo čitanja samo po sebi ne daje pravo izmene.
4. Tek nakon provere laboratorije i prava pristupa čita se ili menja PRG skladište. Nepostojeća i nedozvoljena laboratorija daju isti `404` odgovor, bez čitanja njenih kompetencija.
5. Čitanje veza vraća `laboratoryId`, `laboratoryTitle`, `competencies` i `canManage`. Poslednje polje računa ista ACC politika kao pri izmeni; pri nedostajućoj politici čitanje ostaje moguće uz `false`. Svaka izmena ponavlja autorizaciju, bez oslanjanja na ranije poslatu mogućnost. Odgovori PRG handlera imaju `Cache-Control: no-store`.

ACC politika je registrovana kao singleton, a repozitorijum i članstvo razrešava u zasebnom opsegu. Ne zadržava scoped `DbContext`. Nedostajuća politika odbija izmenu.

## Korisnički ekran

Link „Prikaži kompetencije” u rezultatu pretrage i link iz stvarnog studentskog sadržaja otvaraju `/laboratories/:laboratoryId/competencies`. Ekran prati postojeći beli/plavi izgled aplikacije i koristi stvarnu sesiju kroz `AuthContext.request`.

Ovlašćeni nastavnik vidi pretragu kataloga, checkbox izbor i povezane kompetencije. Svaka promena čuva se pojedinačno preko `PUT` ili `DELETE`, a zatim se veze i `canManage` ponovo učitavaju sa servera. Tokom čuvanja izbor je onemogućen. Student dobija samo prikaz povezanih kompetencija sa opisima; bez učitavanja kataloga i bez kontrola izmene.

Postoje stanja učitavanja, greške sa ponovnim pokušajem, praznog kataloga/veza i pretrage bez rezultata. Greška kataloga zadržava postojeći prikaz veza. Posle nepotvrđene izmene traži se ponovno učitavanje sačuvanog stanja. `AbortController` i odvojeno stanje za korisnika/laboratoriju sprečavaju da zastareli zahtevi zamene novi prikaz.

## Integritet i trajnost

`CompetenciesDbContext` poseduje samo šemu `prg04`, dve poslovne tabele i svoju istoriju migracija. Složeni primarni ključ `(LaboratoryId, CompetencyId)` sprečava duplikate, a strani ključ ka katalogu štiti postojeće kompetencije. Nema direktnog stranog ključa ka LAB tabelama; postojanje i prava proverava aplikaciona granica.

Dodavanje koristi parametrizovani `INSERT ... ON CONFLICT DO NOTHING`, pa su ponovljeni i konkurentni upisi idempotentni. Brisanje uklanja samo navedenu vezu. Čitanje filtrira po laboratoriji i deterministički sortira kompetencije.

## Verifikacija

| Grupa testova | Obuhvaćeno pravilo |
| --- | --- |
| `CompetencyTests` | Stabilni ID-evi, validacija i model veza |
| `CompetencyModelTests` | Vlasništvo šeme, snapshot, SQL migracije i DI registracija |
| `CompetencyEndpointsTests` | Stvarni HTTP host i ACC engine, identitet, prava, serverski `canManage`, promena članstva, IDOR, idempotentnost i bezbedne greške; eksterni store adapteri su test zamene |
| `CompetencyPersistenceTests` | Stvarni PostgreSQL: više kompetencija, trajnost, konkurentni upisi, integritet, migracija i izolacija šeme |
| `LaboratoryCompetencies.test.tsx` | React izbor, prikaz, studentski režim, čuvanje i oporavak od greške |
| `competencies.test.ts` | Frontend API ugovor, sesijski poziv, bezbedne greške i prekid zahteva |

PostgreSQL testovi zahtevaju `PRG04_TEST_ADMIN_CONNECTION_STRING`, prave zasebnu privremenu bazu i uklanjaju samo tu bazu. Bez te konfiguracije preskaču se; preskakanje nije dokaz trajnosti. Komande za izvršavanje i istorijski rezultati nalaze se u [PRG-04-storage.md](PRG-04-storage.md).
