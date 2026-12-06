# Status — Lukin dio REV-05 / IDN-05

**Autor:** Luka Kukić · Tim 4

**Pregled:** 6.12.2026, osnova `main` commit `2ae9d56e` i dopuna trajne isporuke IDN-05.

Ovo je pregled individualnog doprinosa i zajedničkih zavisnosti. Nije potvrda
završenosti cijelog tima, prolaska svih testova na ovoj osnovi ili ispunjenosti
svih uslova odbrane. Pokretanje i dokaze opisuje [KT2-DEMO](KT2-DEMO.md).

## Implementirano na pregledanoj osnovi

| Stavka | Implementacija / trag | Odgovornost |
| --- | --- | --- |
| REV akcije i eksplicitna kursna prava | Politike, serverski identitet, persistent grantovi i odbijanje bez fallback-a na globalnu ulogu. | Luka; Access javni ugovori. |
| Nezavisno odobravanje | Administrator/saradnik nema automatsko approve pravo; samoodobravanje zavisi od politike kursa i eksplicitnih prava. | Luka; domensko pravilo Matija. |
| Transakcioni REV Audit | `ReviewService` i `ITransactionalAuditWriter`; stanje, odluka, potvrda operacije i Audit potvrđuju se zajedno. | Markov API + Lukina integracija + Tim 12. |
| Audit odbijenog pristupa | Produkcioni centralni writer; Deny ostaje Deny uz alarm ako upis ne uspije. | Access/Audit vlasnici; Luka koristi ugovor. |
| Login i MFA HTTP throttling | Anonimni događaji i serverska korelacija; MFA limiter integracija iz [#349](https://github.com/owlCoder/security-lab/pull/349). | Nemanjin limiter; Lukin Audit ugovor i testovi. |
| Prijava zaključanog naloga | `auth.login/Failure` sa `account_locked`; Anonymous akter i nalog kao cilj. | Milanov lockout + Lukina Audit integracija. |
| Password/MFA administratorsko otključavanje | `account.unlock`, dodatna provjera administratora i zabrana samootključavanja; password, MFA ili obje blokade i `account.unlocked` u istoj transakciji; [#547](https://github.com/owlCoder/security-lab/pull/547) je spojen. | Milanov servis; Lukin Audit producent i politika. |
| MFA Audit ugovor | `auth.mfa.throttled`; `account.unlocked` podržava `password`, `mfa`, `both`. Dogovor je prihvaćen kroz [#301](https://github.com/owlCoder/security-lab/pull/301). | Luka i Tim 12; ugovor ne dokazuje izvršavanje svake operacije. |
| `account.locked` priprema i isporuka | Katalog/mapper iz [#512](https://github.com/owlCoder/security-lab/pull/512), dopunjeni atomskim Identity outbox-om, migracijom, claim/ack/retry store-om i worker-om. | Zajednički dogovor Milan/Luka; implementacija koristi potvrđeni ugovor Tima 12. |
| Status reader i modeli | Raspored Identity fajlova usklađen kroz [#309](https://github.com/owlCoder/security-lab/pull/309). | Luka, uz review vlasnika modula. |
| Result Pattern | Rezultati pripreme i operacija, razlikovanje kvara/otkazivanja, zadržana javna kompatibilnost. | [Detalji i design-time granica](RESULT-PATTERN.md). |
| DFD | Jedan dokument sa glavnim REV/login prikazom i zasebnom operacijom otključavanja. | [DATA-FLOW](DATA-FLOW.md), objedinjen kroz [#558](https://github.com/owlCoder/security-lab/pull/558). |

## Završene dopune i preostale zajedničke zavisnosti

| Stavka | Stanje na ovoj osnovi | Naredni korak |
| --- | --- | --- |
| Trajni zapis nastanka password blokade | U ovoj dopuni oba credential puta atomski čuvaju činjenice i stanje isporuke; dispatcher potvrđuje samo Recorded, uz lease, retry i parkiranje. | Prije nove API verzije primijeniti Identity migraciju i runtime prava; vlasnici pregledaju zajedničku dopunu. |
| MFA administratorsko otključavanje | [PR #547](https://github.com/owlCoder/security-lab/pull/547) je spojen. Servis uklanja aktivnu password/MFA blokadu i evidentira `password`, `mfa` ili `both`. | Implementirano; demonstrirati MFA-only/both i rollback kroz integracione testove. |
| Development demo podaci | [PR #595](https://github.com/owlCoder/security-lab/pull/595) je spojen: REV migracije, dva nastavnika, kursna prava i četiri demo revizije. Konflikt ID-ja/emaila prekida povezani seed bez dodjele prava. | Koristiti zajednički seed i stvarnu cookie/MFA prijavu prema [uputstvu](KT2-DEMO.md). Sintetska istorija nije dokaz stvarnog Audit upisa. |
| Stari LAB podaci bez kursa | Bez pouzdanog kursa kreiranje revizije se odbija. | Vlasnici LAB/persistence podataka određuju ispravno dopunjavanje; ne izmišljati pripadnost u autorizaciji. |

`auth.login/Failure` sa `account_locked` opisuje odbijenu prijavu. Sam po sebi
nije dokaz trajno zabilježenog trenutka prelaza u blokadu. Takođe,
`account.status.changed` opisuje Active/Blocked/Archived i ne zamjenjuje
privremenu password/MFA blokadu.

## Davidovi issue-i i granica preostalog rada

U [#261](https://github.com/owlCoder/security-lab/issues/261#issuecomment-7309000800)
David potvrđuje da je Lukin red završen kroz #309. To je premještanje fajlova,
a ne odluka o ukidanju outbox-a. [#270](https://github.com/owlCoder/security-lab/issues/270)
zatvoren je poslije rate-limiting/MFA-unlock dopuna; ne zahtijeva runtime outbox.
Odvojeni dogovor uz [#512](https://github.com/owlCoder/security-lab/pull/512)
opisao je atomsko čuvanje prelaza i dispatcher kao naredni korak; ova dopuna ih implementira.
Nije pronađena Davidova izričita potvrda da se taj dogovor ukida.

Minimalni IDN-05 kriterijum iz specifikacije jeste usporavanje/blokada nakon
prekomjernih neuspješnih pokušaja. Trajni zapis svakog trenutka nastanka blokade
nije izričit zahtjev issue-a #270, ali jeste zaseban zajednički dogovor koji se
sada dovršava. Garancija je trajno čuvanje činjenica i ponovljiva isporuka kada
se Audit oporavi, ne trenutni upis za vrijeme njegovog kvara. MFA nastanak blokade
nije obuhvaćen password mapper-om; MFA otključavanje je već završeno kroz #547.

## Razgraničenje odgovornosti

Lukin dio ne preuzima kompletan lockout algoritam, UI, skladište revizija niti
vlasništvo nad Audit tabelama. Za integraciju se koriste javni ugovori i review
odgovarajućih vlasnika. Za svaku buduću promjenu treba odvojeno dokazati stanje
resursa, upis događaja, rollback i ponašanje pri ponovljenom zahtjevu.

## Review dopuna — Team 21 demo prava, 6.12.2026.

Review #621 otkrio je nedostajuća prava u `scripts/team21/seed-demo.ps1`:
password login provjerava INSERT prava nad outbox tabelama čak i kada još ne
aktivira blokadu. Team 21 Identity runtime sada dobija SELECT/INSERT nad činjenicama
i SELECT/INSERT/UPDATE nad delivery stanjem. Ne dodaju se UPDATE/DELETE/TRUNCATE
prava nad činjenicama. Skripta u završnoj provjeri eksplicitno provjerava ovaj profil.

Svježi seed provjeren je stvarnim Windows PowerShell 5.1 pokretanjem u novoj,
izolovanoj PostgreSQL bazi, uz stvarni API, cookie/MFA prijave i ograničene runtime
uloge: PASS. Ponovljeno pokretanje na istoj bazi takođe je PASS, uključujući
novu provjeru prava; postojeći nalozi i članstva nisu ponovo kreirani. Ovo je dopunska
provjera demo/deployment skripte; produkcioni C# iz prethodne kampanje nije mijenjan.
Logovi ostaju git-ignored u `TestResults/idn05-lockout-outbox/TestResults/outbox-validation/`
(`team21-seed-first.log`, `team21-seed-repeat.log`).

## Završna provjera outbox dopune — 6.12.2026.

Kompletna zvanična skripta `./scripts/audit/test-postgres.ps1` uspješno je završena na osnovi `2ae9d56e` + ovaj paket, Release, 6.12.2026:

| Obim | Prošlo | Palo | Preskočeno |
| --- | ---: | ---: | ---: |
| Cijeli backend, 21 projekat | 7743 | 0 | 267 |
| Platform.Identity.Tests | 2269 | 0 | 0 |
| Platform.Audit.Tests | 850 | 0 | 0 |
| Platform.RateLimiting.Tests | 55 | 0 | 0 |
| Platform.Laboratories.IntegrationTests | 156 | 0 | 0 |
| Novi outbox/dispatcher/HTTP/worker slučajevi | 26 | 0 | 0 |

Redovi projekata i novih slučajeva sadržani su u ukupnom rezultatu i ne sabiraju se ponovo. Skripta je potvrdila obavezne Audit PostgreSQL fixture-e. Preskočene su druge, posebno konfigurisane grupe; njihov puni S-17 zbir je Partial i ne predstavlja se kao potpuna potvrda cijelog projekta. `dotnet ef migrations has-pending-model-changes` potvrđuje usklađen snapshot. `git diff --check` prolazi.

Preskakanja po projektima: Coursework 104, Authoring 17, Laboratories.Tests 3,
LaboratoryPersistence 9, Prerequisites 5, Competencies 9, Platform.Tests 39 i Team21 81.
Nema preskakanja u Identity, Audit, RateLimiting ili Laboratories.IntegrationTests.
Testovi novog password prelaza su dio pune kampanje, ne dodatni zbir.
Lokalni log: `TestResults/idn05-lockout-outbox/TestResults/outbox-validation/backend-final.log`;
TRX: `TestResults/idn05-lockout-outbox/TestResults/audit-s09-a314dcf7bfb24028bac9252a6773632a`.
Logovi i TRX ostaju git-ignored. Ova provjera obuhvata storage i delivery dio ranijeg
dogovora, ali ne proglašava cijeli tim ili sve druge module završenim.

## Provjera osnove prije outbox dopune — 6.12.2026.

Osnova `2ae9d56e`, Release, aktivan Docker/PostgreSQL. Ovi rezultati pripadaju osnovi prije outbox dopune, ne novom produkcionom kodu.

| Grupa | Prošlo | Palo | Preskočeno |
| --- | ---: | ---: | ---: |
| Platform.Tests, filter `FullyQualifiedName~Revision` | 141 | 0 | 0 |
| Platform.RateLimiting.Tests, cijeli projekat | 55 | 0 | 0 |
| Platform.Identity.Tests, filter `FullyQualifiedName~Audit\|FullyQualifiedName~Unlock\|FullyQualifiedName~Lockout` | 402 | 0 | 0 |
| Platform.Laboratories.IntegrationTests, cijeli projekat | 156 | 0 | 0 |
| Ukupno, bez preklapanja projekata | 754 | 0 | 0 |

Integraciona grupa uključuje popravljeni seed iz #595, stvarni REV HTTP tok,
ponovljene zahtjeve i Audit rollback. Ovo nije puna kampanja cijelog repozitorijuma.
Postojeća compiler upozorenja iz drugih testova nisu predstavljena kao ispravljena.
Lokalni logovi/TRX su u `TestResults/luka-final-check/TestResults/final-validation/`.

### Granice procjene prema pravilima 5.1 i 5.2

| Kriterijum | Nalaz za pregledani individualni dio |
| --- | --- |
| SOLID | Politike koriste ugovore čitača/prava, mapper priprema poruku, javni Audit writer upisuje; nije pronađeno konkretno novo kršenje u pregledanim tokovima. Testovi sami nisu formalni dokaz svih SOLID principa. |
| Neobrađeni kvarovi | Negativni Audit/rollback/otkazivanje tokovi imaju testove. Jedina direktna `throw` linija u REV authorization folderu jeste dokumentovana design-time konfiguraciona provjera. Tehnički kvar nije očekivana poslovna greška. |
| Obavezni zahtjevi | Provjereni eksplicitna prava, politika samoodobravanja, REV Audit, throttle i unlock. Ova dopuna dodaje trajne password prelaze i isporuku; automatski MFA prelazi ostaju van password ugovora. |
| Automatizovani testovi | Gore navedene četiri grupe prolaze bez preskakanja. |
| Samostalno objašnjenje i AI | AI-USAGE i uputstvo postoje; studentovo samostalno razumijevanje provjerava se na odbrani i ne može se potvrditi testovima. |
| Individualni doprinos | Sačuvani PR-ovi i istorija, uključujući #309, #512, #558 i #577. |
| Ozbiljni bezbjednosni propusti | Pregledani su fail-closed pristup, nedavanje approve prava globalnom ulogom, osjetljivi Audit podaci i transakcioni rollback; nije pronađen novi blokirajući nalaz u tim tokovima. |
| Pokretanje i seed | Zajednički Development seed i regresioni testovi postoje. Ova kampanja dokazuje izolovane testne tokove; ručna browser demonstracija na računaru asistenta nije izvršena. |

Pravila 5.2 govore o višestrukim kršenjima, ne o automatskoj eliminaciji zbog
jedne pojave. Ovaj pregled nije odluka asistenta niti garancija ishoda odbrane.

## Istorijska evidencija

| Osnova / provjera | Sačuvani rezultat | Granica dokaza |
| --- | --- | --- |
| 23.11.2026, `e2c97fe` i tadašnja dopuna | 158 ciljanih testova; puna backend kampanja 2370 prošlo, 0 palo, 70 preskočeno. | Ciljana grupa je sadržana u punoj kampanji; ne sabira se ponovo. |
| 19.11.2026, `b43cdd0`, PR #212 | 153 ciljana testa prošla. | Tadašnja REV autorizacija, REV HTTP i Identity Audit integracija. |

Ovo nisu brojevi testova današnjeg main-a. Raniji nalazi ostaju u
[TEST-EVIDENCE](TEST-EVIDENCE.md), [KT2-DEMO](KT2-DEMO.md) i
[RESULT-PATTERN](RESULT-PATTERN.md), uz datume i commit-e koje navode.
Korištenje AI pomoći opisano je u [AI-USAGE](AI-USAGE.md).
