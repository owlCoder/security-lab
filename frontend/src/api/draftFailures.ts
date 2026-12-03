import type { DraftsFailure } from './draftsResult'

const VALIDATION_MESSAGE = 'Podaci nacrta nisu prošli proveru. Proverite naziv, cilj i tip laboratorije.'
const DEFAULT_MESSAGE = 'Zahtev za nacrte nije uspeo. Pokušajte ponovo.'
const INVALID_RESPONSE_MESSAGE = 'Server je vratio neočekivan odgovor za nacrte.'

// Server ne diktira tekst poruke: prikazuju se samo naše poruke, da greška ne otkrije interne detalje.
// Novi status se dodaje u ovu tabelu, bez izmene logike.
const MESSAGES: Readonly<Record<number, string>> = {
  400: VALIDATION_MESSAGE,
  422: VALIDATION_MESSAGE,
  401: 'Sesija je istekla. Prijavite se ponovo.',
  403: 'Nemate pravo da radite sa nacrtima zadataka.',
  409: 'Podaci su u međuvremenu izmenjeni. Osvežite prikaz i pokušajte ponovo.',
  429: 'Previše zahteva. Pokušajte ponovo za nekoliko trenutaka.',
  503: 'Nacrti trenutno nisu dostupni. Pokušajte ponovo.',
}

export const NETWORK_FAILURE: DraftsFailure = {
  status: 0,
  message: 'Server nije dostupan. Proverite vezu i pokušajte ponovo.',
}

export function failureForStatus(status: number): DraftsFailure {
  return { status, message: MESSAGES[status] ?? DEFAULT_MESSAGE }
}

export function invalidResponseFailure(status: number): DraftsFailure {
  return { status, message: INVALID_RESPONSE_MESSAGE }
}
