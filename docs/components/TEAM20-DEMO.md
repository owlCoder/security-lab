# Tim 20 — ponovljiva priprema i demonstracija

Osnova: `origin/main` `1b806eed`, lokalna dopuna `fix/team20-demo-readiness`, 5. 12. 2026.

## Priprema baze (Osoba 2)

Potreban je .NET 10 i pokrenut Docker Desktop. Iz korena repozitorijuma:

```powershell
./scripts/seed-team20-demo.ps1
```

Skripta pravi potpuno novi `securitylab-team20-demo-*` kontejner i bazu
`team20_demo_*`, sa slučajnom lozinkom i portom vezanim samo za 127.0.0.1.
Ne čita `.env`, ne pristupa razvojnim bazama i ne menja postojeće kontejnere.
Alat `tools/Team20.DemoSeed` koristi postojeći `LaboratoryDbContext` i migracije.
Nije registrovan u produkcionom hostu i ne dodaje produkcione API rute.

Podaci: dve laboratorije sa LAB-01 statusom Published, jedan Draft, svih pet
metapodataka i relacija „Analiza dnevnika zahteva Osnove pristupa”. Identifikatori
laboratorija su `20200000-0000-0000-0000-000000000001` do `...0003`.
Ponovljeni unos u istu bazu ne pravi duplikate; izmenjen zapis se odbija umesto
prepisivanja. Manifest bez tajni je u `TestResults/team20-demo-*/manifest.json`.
Skripta ispisuje komandu za pregled i uklanjanje isključivo svog kontejnera.

Za automatsku proveru i čišćenje novog kontejnera:

```powershell
./scripts/seed-team20-demo.ps1 -VerifyRepeat -CleanUp
```

## Granice pripreme

Ovo je seed baze LAB-02/LAB-06, ne kompletna prijava ili objava platforme.
Referentni ID-jevi kursa/nastavnika/studenta nisu novonapravljeni nalozi.
IDN sesije, članstvo i javni sadržaj/objave moraju biti pripremljeni po ugovorima
njihovih vlasnika, ili zamenjeni jasno označenim spoljnim stubovima u izolovanom
demou. LAB-01 status Published nije isto što i objava u LAB-04/REV. Sam seed zato
ne dokazuje da su laboratorije vidljive u browseru.

Stvarni završeci i zaštita pokretanja pokušaja čekaju tim 15. Ne praviti fiktivne
uspešne završetke u produkcionoj registraciji i ne menjati ASN-04 radi ovog demoa.
Obaveštavanje asistenta o blokadi i Tapiz evidencija obavljaju se stvarno; ovaj
dokument nije potvrda da su poruke poslate.

## Redosled demonstracije kada su spoljni preduslovi pripremljeni

1. Nastavnik: forma za unos/izmenu, pogrešan unos i greške uz polja (Osobe 3/4/6).
2. Baza: pokazati iste ID-jeve, pet polja i relaciju preduslova (Osoba 2).
3. Katalog: nastavnik vidi dozvoljene nacrte; student samo objavljene dozvoljene
   laboratorije, pet polja u spisku i detaljima; nedozvoljeni i nepostojeći detalji
   daju 404 (Osoba 5).
4. Nastavnik: izabrati preduslov po nazivu; serveru ide isti ID. Pokazati odbijen
   ciklus i očuvan spisak (Osobe 1/8/10). Ručni ID ostaje ako naziv nije dostupan.
5. Student: katalog prikazuje zaključanu laboratoriju i nedostajući preduslov;
   greška servera nije otključavanje (Osobe 7/9/10).
6. Dokaz stvarnog završetka i direktnog odbijenog pokretanja odložiti do integracije
   sa timom 15. Izolovani test sa stubom nije dokaz gotove produkcione integracije.

Izvršena provera seed baze i automatski testovi beleže se odvojeno od ručne browser
demonstracije. Ručna demonstracija ovim dokumentom nije proglašena izvedenom.
