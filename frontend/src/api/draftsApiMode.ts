/** Build-time prekidač: VITE_DRAFTS_API=true uključuje serverski režim stranice. */
export function isDraftsApiEnabled(): boolean {
  return import.meta.env.VITE_DRAFTS_API === 'true'
}
