# IDN-05 — trajan Audit zapis nastanka password blokade

Status dopune, 6.12.2026: implementirani atomsko hvatanje prelaza, Identity migracija,
javni outbox store, dispatcher i background worker. Katalog/mapper su iz #512,
a potvrda Tima 12 je u #431/#512. Ovo je password prelaz; MFA nastanak blokade
nije dodat ovom dopunom. Administratorsko password/MFA otključavanje je zasebna
operacija iz #547. Zatvaranje #270 nije dokaz da je ovaj zaseban tok ranije postojao.

## Zašto poseban događaj

`auth.login/Failure` sa `account_locked` opisuje odbijenu prijavu, uključujući
svaki naredni pokušaj na već zaključanom nalogu. `account.locked/Success` opisuje
jedan stvarni prelaz u password blokadu. Prijava i dalje vraća generički 401;
prekoračenje IP limita i dalje daje 429 sa Retry-After i svojim anonimnim događajem.

## Atomsko čuvanje i javni ugovor

`EfCredentialStore.ReserveAttemptAsync` i `LockIfLimitReachedAsync` izvršavaju
PostgreSQL CTE: promjena naloga, unos nepromjenljivih činjenica u
`identity.lockout_audit_outbox` i unos stanja u `identity.lockout_audit_deliveries`
jesu jedna SQL naredba. Neuspjeh bilo kojeg unosa poništava cijelu naredbu.
Nepoznat email, već aktivna blokada i pokušaj ispod praga ne stvaraju događaj.
Konkurentni pokušaji serijalizuju se nad nalogom. Novi prelaz poslije isteka
blokade dobija novi EventId; prethodni zapis ostaje.

Sačuvani su EventId, potvrđeni AccountId, ServiceActorId, serverska korelacija,
lockoutStartedAt i lockoutEnd. Store koristi javni `ICorrelationContext`; samo
ako nema važeće serverske korelacije generiše novu. Korelacija se ne uzima iz
proizvoljnog klijentskog zaglavlja. Poslije čuvanja nema regenerisanja činjenica.
PostgreSQL normalizuje preciznost vremena, a mapper uvijek dobija te iste pročitane
vrijednosti. Trigger odbija UPDATE činjenica. Runtime ne dobija DELETE/UPDATE
prava nad njima; migrator i testni Respawn imaju odvojene odgovornosti.

`ILockoutAuditOutboxStore` vraća postojeći `AccountOperationResult<T>`:
Success, Failure ili Canceled. Failure označava tehničku nedostupnost, bez
osjetljivih dijagnostičkih poruka. False iz ack/retry/park znači izgubljen ili
istekao lease, ne potvrdu isporuke. `now` se eksplicitno prosljeđuje i kod
izmjena stanja da bi istekao lease bio odbijen čak i prije novog preuzimanja.
Javni credential ugovor i CredentialVerifier nisu promijenjeni; capture i
serverski kontekst pripadaju EF adapteru koji potvrđuje prelaz.

## Isporuka i oporavak

- Worker je registrovan u IdentityModule, uključen podrazumijevano. Svakih pet
  sekundi pravi zaseban DI scope i traži do deset dospjelih poruka.
- Claim koristi `FOR UPDATE SKIP LOCKED`, token i lease od dvije minute. Činjenice
  ostaju odvojene od promjenljivih attempts/nextAttemptAt/ack/park vrijednosti.
- Mapper provjerava ID-jeve, korelaciju i vremenski interval. Dispatcher provjerava
  i sačuvanog Service aktera, pa koristi javni `ITrustedAuditWriter`, bez HttpContext-a.
- `Recorded` sa istim EventId jedini dozvoljava acknowledgement. Kvar ili prekid
  između upisa i ack ostavlja poruku za ponavljanje poslije lease-a. Audit
  deduplikacija vraća Recorded za isti ID/sadržaj, bez drugog događaja.
- Unavailable, tehnički kvar ili rok pisanja ostavljaju trajni zapis uz eksponencijalni
  retry od 2 sekunde do 5 minuta. Per-write token ima kooperativni rok 10 sekundi;
  scope se ne odlaže dok provider ne završi. Provider koji ignoriše otkazivanje može
  zadržati taj worker, ali se HTTP prijava ne čeka i nova paralelna petlja se ne pravi.
- Rejected, EventIdConflict, neispravne činjenice ili nepodudaran Recorded ID
  parkiraju poruku uz bezbjedan Error alarm. Nema beskonačnog automatskog retry-a
  trajno neispravne poruke niti njenog brisanja.
- Ako claim/ack/retry/park ne uspije, činjenice se ne brišu; lease dozvoljava
  kasniji oporavak. Gašenje procesa ne zavisi od originalnog HTTP tokena.

Garancija je atomski sačuvan dokaz i ponovljiva isporuka kada se zavisnosti oporave.
Nije obećanje trenutnog Audit upisa dok je Audit nedostupan. Kvar isporuke ne
poništava već potvrđenu bezbjednosnu blokadu i ne dozvoljava prijavu.

## Konfiguracija i uvođenje

1. Prije pokretanja nove API verzije primijeniti Identity migracije na stvarnoj
   Identity bazi. Development koristi postojeću pripremu; za drugo okruženje:

   ```powershell
   dotnet ef database update --project backend/Platform.Identity --context PlatformIdentityDbContext
   ```

2. API/worker koristi Identity runtime konekciju za outbox; javni Audit writer koristi
   Audit konekciju. Fizičke baze mogu biti različite, jer ovo nije distribuirana transakcija.
3. Za postojeći ograničeni Identity runtime nalog dodati prava iz
   [grant-lockout-audit-runtime.sql](../../../scripts/identity/grant-lockout-audit-runtime.sql).
   Skripta ne kreira nalog ni lozinku i ne daje administratorska prava. Ciljni nalog
   ne smije biti vlasnik tabela/superuser niti već imati naslijeđena prava izmjene
   činjenica; skripta dodaje prava i ne ukida ranije dodijeljena prava. Audit runtime
   zahtijeva postojeća USAGE/SELECT/INSERT prava javnog writer-a.
4. `Identity__LockoutAudit__Enabled=false` privremeno zaustavlja isporuku, ali ne
   isključuje atomsko čuvanje. Nakon ponovnog uključivanja red se nastavlja prazniti.
   Test hostovi ga isključuju kada ručno pokreću dispatcher ili nemaju Identity bazu.
5. Ne brisati stare poruke pri objavljivanju nove verzije. Parkirane poruke zahtijevaju
   istragu i kontrolisano ponovno puštanje poslije ispravke uzroka, bez izmjene činjenica.

## Podaci i bezbjednost

`account.locked` ima samo Success, Service aktera i potvrđeni Account cilj, bez kursa.
Detalji su tačno `lockoutKind=password`, `lockoutStartedAt` i `lockoutEnd`.
`OccurredAt` je vrijeme Audit upisa, a lockoutStartedAt vrijeme stvarnog prelaza.
Nema emaila, lozinke, tokena, cookie-ja, IP-a, TOTP tajne ili slobodnog teksta.
Alarmi sadrže EventId i zatvoreni kod kvara, ne sirovu grešku providera.

## Provjera

```powershell
dotnet test backend/Platform.Identity.Tests --configuration Release
dotnet test backend/Platform.Audit.Tests --configuration Release
```

Novi testovi koriste zajednički host/PostgreSQL, Moq i stvarni Audit writer sa
ograničenim runtime nalogom. Obuhvaćeni su oba prelaza, konkurencija, rollback
kada outbox ne može biti upisan, nepromjenljivost, serverska korelacija, lease,
stari token, budući retry, parkiranje, oporavak Audita, replay nakon Recorded prije
ack-a, dva dispatchera i automatski worker bez HTTP zahtjeva. To je dopuna
postojećih credential, MFA, unlock, rate-limiting i Audit testova.
