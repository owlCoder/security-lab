# Tim 20 — proverljivi tragovi doprinosa

Izvor: lokalna Git istorija do osnove `3f1c197d`. Raspored uloga je iz KT1/KT2
podele; navedeni Git autori i commitovi su tragovi, ne potvrda formalnog spiska
članova ili isključivog autorstva nad svakim fajlom. Članovi treba da potvrde
mapiranje naloga, svoje dodatne PR-ove i stvarne Tapiz kartice.

| Osoba / obim | Git trag izvornog ili relevantnog rada | Dodatna potvrda |
|---|---|---|
| 1 — model metapodataka / API preduslova | `95183750` (dragananikic, #43); `a9338718`, `9f1cd277` (Dragana Nikic, API integracija) | Potvrditi kompletan lični KT1/KT2 obim i Tapiz |
| 2 — skladište | `a46545f3` (dbracika29-hash, #56); `PostgresLaboratoryStore` i migracije | Potvrditi ime/nalog i dodatne PR-ove |
| 3 — validacija | `d3c95e37` (danijelasavic1802, #77) | Potvrditi KT2 dopune i Tapiz |
| 4 — metadata API | `3906b0c8`, `22bac235`, `3e28bc90` (andricanastasija) | Potvrditi veze na sve lične PR-ove |
| 5 — katalog | `87b6e93d` (#139), `672f22f8` (#385), Sara Radojičić | Dodatno #519 i #536; nije autorstvo nad celim mainom |
| 6 — nastavnička forma | `856a1bc5`, `77d0707d` (teodorav79) | Potvrditi lične PR-ove i Tapiz |
| 7 — studentski katalog | `79accc93`, `ebe27b88` (msara24); KT2 #388 | Potvrditi ime i kartice |
| 8 — bezbedan upis preduslova | `41a14e4b`, `dae4df64`, `160c274c` (danijela76); #213 | Potvrditi ime i kartice |
| 9 — provera pristupa | `a1e5a285` (Andjela Nosovic, #79), `4bacd04f`, `bf6dc1a2` (nosa-18) | Stvarni završeci i ASN integracija ostaju otvoreni |
| 10 — ekrani preduslova | `8f78d19b`, `932591d1`, `3cbd6b0a` (emilijarikic10); #381 | Potvrditi ceo lični KT2 obim |

Naknadne ispravke Sare: `f1a67698` / #519 (LAB-06 Result dopuna),
`ed961ce0` / #536 (validacija, obrada grešaka i regresioni testovi nad timskim
komponentama). One ne prenose izvorno autorstvo ostalih komponenti na Saru.
Merge autor i osoba koja je pregledala PR nisu automatski autor koda koji spajaju.

## Evidencija pregleda i predaje — nije zatvorena

Pri read-only proveri opisa #139, #385, #519 i #536 nisu pronađeni Tapiz URL-ovi.
Moguće veze na samim karticama nisu pregledane. Odobrenja su prisutna, ali
pripadnost recenzenata drugom timu nije formalno potvrđena. Git istorija pokazuje
LAB-06 doprinos naloga nosa-18 u ovom timskom obimu, pa njegovo odobrenje #536 nije
dokaz međutimskog pregleda. Potrebna je provera stvarnog spiska timova.

Za svaki PR evidentirati: stvarni Tapiz URL, recenzenta, njegov drugi tim, APPROVE
nad poslednjim commitom i CI rezultat pre merge-a. Nedostajuće dokaze ne dopisivati
kao da su postojali pre spajanja; sledeći postupak usaglasiti sa predmetnim
asistentom ako je potrebno. Ovaj dokument ne šalje poruke i ne menja istoriju PR-a.

Svaki član lično opisuje upotrebu AI prema §10.1 i mora da razume i odbrani svoj
kod. Ova tabela ne potvrđuje spremnost za odbranu niti daje izjavu u tuđe ime.
