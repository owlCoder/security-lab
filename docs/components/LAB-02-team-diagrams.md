# LAB-02 — timski dijagrami (Tim 20)

Ovaj fajl prikazuje ceo tok LAB-02: model i validaciju metapodataka, perzistenciju, nastavničku formu, API metapodataka, katalog i njegov korisnički interfejs. Ne zamenjuje lični opis Osobe 6 u [LAB-02-frontend.md](LAB-02-frontend.md) i ne obuhvata LAB-06, koji ima zaseban dokument.

**Osnova za pregled:** lokalna grana `fix/team20-demo-readiness`, osnova `origin/main` `1b806eed`, 5. 12. 2026. Ovo opisuje pregledani kod; ne tvrdi da su lokalne dopune već spojene na main. LAB-05 i LAB-04 su zavisnosti drugih timova.

## Dijagram arhitekture

```mermaid
flowchart LR
  subgraph CLIENT["Pregledač — nepouzdana zona"]
    FORM["TeacherMetadataForm — Osoba 6"]
    CATALOG["LabCatalog + LabCard — Osoba 7"]
    EDITOR["PrerequisitesEditor — Osoba 10"]
    DETAIL["StudentPrerequisites — Osoba 10"]
  end
  subgraph API["Platform.Api — granica poverenja"]
    GUARD["Sesija, aktivnost naloga, centralni Access; CSRF za izmene"]
    META["LaboratoryMetadataEndpoints — Osoba 4"]
    CAT["CatalogEndpoints + CatalogService — Osoba 5"]
    VALID["LaboratoryMetadata.Create + validator — Osobe 1/3"]
    META_REPO["ILaboratoryMetadataRepository"]
    META_STORE["ILaboratoryMetadataStore"]
    LABS["ILaboratoryRepository — postojeći LAB-01 identitet"]
    VIS["ILabPublicContentReader + ICourseMembership; politika vidljivosti"]
    PRE["PrerequisitesController — Osoba 1"]
    ACCESS["LabAccessController + PrerequisiteAccessService — Osoba 9"]
    PR_REPO["IPrerequisiteRepository — Osoba 8"]
    DONE["ICompletedLaboratories: NoCompletedLaboratories — privremeno"]
  end
  FORM -->|"metadata GET/POST/PATCH; LAB-01 naziv"| GUARD
  CATALOG -->|"GET /api/catalog/ i /access"| GUARD
  EDITOR -->|"katalog naziva; isti POST/DELETE preduslova po ID-ju"| GUARD
  DETAIL -->|"GET /access; dozvoljeni nazivi kataloga"| GUARD
  GUARD --> META
  GUARD --> CAT
  GUARD --> PRE
  GUARD --> ACCESS
  META --> VALID
  META --> META_REPO
  META --> LABS
  CAT --> META_STORE
  CAT --> LABS
  CAT --> VIS
  PRE --> PR_REPO
  ACCESS --> VIS
  ACCESS --> PR_REPO
  ACCESS --> DONE
  subgraph STORAGE["Skladište — izbor konfiguracijom"]
    PG["PostgresLaboratoryStore; transakcija i advisory lock za preduslove"]
    DB[("PostgreSQL authoring: laboratories, lab_prerequisites, lab_revisions")]
    MEM["Development bez Authoring: memorijski repozitorijumi"]
  end
  META_REPO -->|"PersistentMetadataRepository"| PG
  META_STORE --> PG
  LABS -->|"PostgresLaboratoryRepository"| PG
  PR_REPO -->|"LabPrerequisiteStoreAdapter"| PG
  PG --> DB
  META_REPO --> MEM
  META_STORE -->|"MetadataCatalogStore — isti metadata repozitorijum"| MEM
  LABS --> MEM
  PR_REPO --> MEM
  ASN["Tim 15: pokretanje pokušaja i završeci"] -. "integracije nisu povezane" .-> ACCESS
```

Uspešni odgovori i greške vraćaju se kroz odgovarajući endpoint. `LaboratoryStorageOperation` prevodi prepoznate greške baze u kontrolisan neuspeh; ne menja autorizaciju. Izbor naziva koristi postojeći autorizovani katalog i serveru šalje ID, bez nove politike pretrage ili vidljivosti. Status LAB-01 zapisa nije sam po sebi objava javnog sadržaja u LAB-04/REV.

## Dijagram toka podataka (DFD)

DFD je proveren prema osnovi `1b806eed` i lokalnoj dopuni izbora preduslova. LAB-02 DFD pripada Osobi 5; LAB-06 ima zaseban tok u `LAB-06-prerequisites.md`. Stvarni završeci i pokretanje pokušaja nisu proglašeni povezanim.

```mermaid
flowchart LR
  USER["Student ili nastavnik"]
  UI["Pregledač / klijent kataloga<br/>nepouzdana zona"]
  USER -->|"zahtev za spisak ili ID laboratorije"| UI

  subgraph SERVER["Granica poverenja: Platform.Api"]
    AUTH["Centralna autorizacija: CatalogReadPolicy<br/>validna aktivna sesija i aktivan nalog"]
    LIST["GET /api/catalog/<br/>spisak laboratorija"]
    DETAIL["GET /api/catalog/{id}<br/>detalji laboratorije"]
    SERVICE["CatalogService<br/>povezivanje po istom LaboratoryId"]
    LABS["ILaboratoryRepository<br/>ID, naziv i status"]
    META["ILaboratoryMetadataStore<br/>cilj, težina, tip i oznake"]
    VIS["ILabPublicContentReader + ICourseMembership<br/>postojeći CatalogVisibilityPolicy"]
    RESULT["Samo dozvoljeni metapodaci<br/>title, objective, difficulty, type, tags"]
    EDIT["API metapodataka osobe 4<br/>autorizacija i validacija"]
    REPO["ILaboratoryMetadataRepository"]
    AUTH --> LIST
    AUTH --> DETAIL
    LIST --> SERVICE
    SERVICE --> LABS
    SERVICE --> META
    LIST -->|"provera svake laboratorije pre odgovora"| VIS
    DETAIL -->|"provera vidljivosti pre čitanja metapodataka"| VIS
    VIS -->|"dozvoljeni detalji"| SERVICE
    SERVICE -->|"kandidati za spisak / dozvoljeni detalji"| RESULT
    VIS -->|"iz spiska se izostavlja nedozvoljeni ID"| RESULT
    EDIT --> REPO
  end

  subgraph STORAGE["Granica skladišta"]
    DB[("PostgreSQL authoring.laboratories<br/>ConnectionStrings:Authoring je podešen")]
    MEMORY[("Razvojna memorijska skladišta<br/>Development bez Authoring konekcije")]
  end

  UI -->|"HTTP zahtev + session cookie; kriterijumi samo za spisak"| AUTH
  AUTH -->|"401/403: odbijen pristup"| UI
  LABS -->|"PostgresLaboratoryRepository → ILaboratoryStore"| DB
  META -->|"PostgresLaboratoryStore.ReadMetadataAsync"| DB
  REPO -->|"PersistentMetadataRepository → isti store"| DB
  LABS -->|"InMemoryLaboratoryRepository"| MEMORY
  REPO -->|"InMemoryLaboratoryMetadataRepository"| MEMORY
  META -->|"MetadataCatalogStore → isti metadata repozitorijum"| MEMORY
  RESULT -->|"200: spisak ili detalji, bez nedozvoljenih zapisa"| UI
  DETAIL -->|"404: nepostojeća ili nedozvoljena laboratorija / bez metapodataka"| UI
  SERVICE -->|"neispravni podaci / nedostupno skladište: generički 503"| UI
```

**Pravila toka:** naziv dolazi iz LAB-01 laboratorije, a ostala četiri polja iz metapodataka vezanih za isti ID. Podaci javnog sadržaja služe za proveru vidljivosti, ne kao zamena za sačuvane metapodatke. Nastavnik kursa može videti i nacrt; student kursa vidi samo objavljene laboratorije. Postojeće politike se ne menjaju. Pri spisku `CatalogService` prvo čita kandidate, a endpoint ih proverava pre slanja klijentu; kod detalja vidljivost se proverava pre čitanja kataloških metapodataka. Nepostojeći i nedozvoljeni detalji daju 404. Katalog ne vraća evaluatorski ključ niti studentske odgovore.

U PostgreSQL režimu API za izmenu i katalog koriste isti `PostgresLaboratoryStore`. U razvojnom memorijskom režimu `MetadataCatalogStore` čita isti repozitorijum u koji nastavnički API upisuje. Bez registrovanog metadata skladišta rute kataloga se ne uključuju. DFD ne tvrdi da je baza proverena samo zato što postoji njen kod; izvršavanje integracionih testova je poseban dokaz.

Dopuna toka čitanja: detalji posle provere vidljivosti koriste `GetLaboratoryAsync(id)`, bez učitavanja celog kataloga. `CatalogReadResult<T>` razlikuje odsustvo metapodataka od neispravnih sačuvanih podataka i nedostupnosti skladišta. Očekivane infrastrukturne greške kataloških zavisnosti takođe se prevode u generički 503; odgovor ne sadrži detalje baze. Pravila vidljivosti i uspešni odgovori nisu promenjeni.

## Stanje i preostalo usaglašavanje

- **U `main`:** LAB-02 model, validator, metadata API, `ILaboratoryMetadataStore`, PostgreSQL store i LAB-01 identitet/naziv laboratorije. API sloj koristi adapter `PersistentMetadataRepository` kada je PostgreSQL konfigurisan, a razvojno memorijsko skladište lokalno.
- **LAB-02 tok u ovoj grani:** nastavnik bira aktivni kurs; server proverava članstvo; forma kreira laboratoriju, čuva metapodatke i koristi zaštićeni metadata GET za učitavanje nacrta.
- **Tok kataloga:** student koristi zasebni javni katalog i politiku vidljivosti; katalog nije izvor podataka za nastavničku izmenu.
- **Perzistencija:** lokalni razvoj koristi memorijska skladišta; trajno čuvanje koristi adaptere ka PostgreSQL skladištu kada su konekcije konfigurisane.
