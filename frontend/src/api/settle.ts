export type Settled<T> =
  | { readonly ok: true; readonly value: T }
  | { readonly ok: false }

/**
 * Pretvara odbijeni promise u vrednost. Jedino mesto u pozivima ka serveru gde se obrađuje
 * odbijanje (mrežni prekid, neispravan JSON), pa ostatak koda radi samo sa rezultatima.
 */
export function settle<T>(promise: Promise<T>): Promise<Settled<T>> {
  return promise.then<Settled<T>, Settled<T>>(
    value => ({ ok: true, value }),
    () => ({ ok: false }),
  )
}
