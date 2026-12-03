import { isDraftStatus, isLabType } from '../components/drafts/DraftTypes'
import type { Draft } from '../components/drafts/DraftTypes'

function isRecord(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
}

/**
 * Iz odgovora servera uzima samo ono što ekran prikazuje; polja kao što je ownerId
 * ne prelaze u stanje klijenta. Vraća null kada odgovor nije ispravan nacrt.
 */
export function parseDraft(value: unknown): Draft | null {
  if (!isRecord(value)) return null
  const { id, title, goal, type, status } = value
  if (typeof id !== 'string' || id.trim() === '') return null
  if (typeof title !== 'string' || typeof goal !== 'string') return null
  if (!isLabType(type) || !isDraftStatus(status)) return null
  return { id, title, goal, type, status }
}

/** Telo liste je { drafts: [...] }. Jedan neispravan nacrt odbacuje celu listu. */
export function parseDraftList(body: unknown): Draft[] | null {
  if (!isRecord(body) || !Array.isArray(body.drafts)) return null
  const drafts: Draft[] = []
  for (const item of body.drafts) {
    const draft = parseDraft(item)
    if (!draft) return null
    drafts.push(draft)
  }
  return drafts
}
