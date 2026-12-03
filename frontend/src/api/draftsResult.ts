// Ishod operacije sa nacrtima. Neuspeh je vrednost, ne izuzetak.

export type DraftsFailure = {
  readonly status: number
  readonly message: string
}

export type DraftsResult<T> =
  | { readonly ok: true; readonly value: T }
  | { readonly ok: false; readonly failure: DraftsFailure }

export function succeed<T>(value: T): DraftsResult<T> {
  return { ok: true, value }
}

export function fail(failure: DraftsFailure): DraftsResult<never> {
  return { ok: false, failure }
}
