import type { AuthContextValue } from '../types/auth'
import { failureForStatus, invalidResponseFailure, NETWORK_FAILURE } from './draftFailures'
import { parseDraft, parseDraftList } from './draftParser'
import type { DraftsGateway } from './draftsGateway'
import { fail, succeed } from './draftsResult'
import type { DraftsResult } from './draftsResult'
import { settle } from './settle'

// AUT-01: pozivi ka serveru za nacrte zadataka.
// Ugovor koji se očekuje od servera (oblik nacrta prati DraftResponse iz authoring modula):
//   GET  /api/authoring/drafts  -> 200 { drafts: DraftResponse[] }
//   POST /api/authoring/drafts  telo { labId, title, goal, type } -> 201 DraftResponse
// Server proverava labId i dodeljuje ID nacrta, status i vlasnika.
export const DRAFTS_PATH = '/api/authoring/drafts'

export type DraftsRequest = AuthContextValue['request']

async function send(request: DraftsRequest, init: RequestInit): Promise<DraftsResult<Response>> {
  const sent = await settle(request(DRAFTS_PATH, init))
  if (!sent.ok) return fail(NETWORK_FAILURE)
  if (!sent.value.ok) return fail(failureForStatus(sent.value.status))
  return succeed(sent.value)
}

async function readJson(response: Response): Promise<DraftsResult<unknown>> {
  const body = await settle(response.json() as Promise<unknown>)
  return body.ok ? succeed(body.value) : fail(invalidResponseFailure(response.status))
}

export function createHttpDraftsGateway(request: DraftsRequest): DraftsGateway {
  return {
    persistsOnServer: true,

    async list(signal) {
      const sent = await send(request, { method: 'GET', cache: 'no-store', signal })
      if (!sent.ok) return sent

      const body = await readJson(sent.value)
      if (!body.ok) return body

      const drafts = parseDraftList(body.value)
      return drafts ? succeed(drafts) : fail(invalidResponseFailure(sent.value.status))
    },

    async create(data, signal) {
      const labId = data.labId?.trim()
      if (!labId) {
        return fail({ status: 400, message: 'Izaberite laboratoriju za nacrt.' })
      }

      const sent = await send(request, {
        method: 'POST',
        cache: 'no-store',
        headers: { 'Content-Type': 'application/json' },
        // Samo polja koja bira korisnik; ID, status i vlasnika dodeljuje server.
        body: JSON.stringify({ labId, title: data.title, goal: data.goal, type: data.type }),
        signal,
      })
      if (!sent.ok) return sent
      if (sent.value.status !== 201) return fail(invalidResponseFailure(sent.value.status))

      const body = await readJson(sent.value)
      if (!body.ok) return body

      const draft = parseDraft(body.value)
      return draft ? succeed(draft) : fail(invalidResponseFailure(sent.value.status))
    },
  }
}
