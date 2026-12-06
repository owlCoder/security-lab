import { afterEach, describe, expect, it, vi } from 'vitest'
import { apiFetch } from '../auth/apiClient'
import { CSRF_HEADER, CSRF_TOKEN_URL } from '../auth/csrf'
import { createHttpDraftsGateway, DRAFTS_PATH } from './httpDraftsGateway'

const FRESH_TOKEN = 'fresh-token'

const serverDraft = {
  id: '5d2f3f0e-7b1c-4a52-9e0b-1c2d3e4f5a6b',
  ownerId: '11111111-1111-1111-1111-111111111111',
  status: 'Draft',
  version: 1,
  title: 'Pristup nastavnika',
  goal: '',
  type: 'AccessControl',
  correlationId: 'abc',
}

const newDraft = {
  labId: '9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d',
  title: 'Pristup nastavnika',
  goal: '',
  type: 'AccessControl',
} as const

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

// Gateway nad pravim zajedničkim zahtevom (apiFetch sa csrfFetch), a samo fetch je lažan.
function gatewayOver(fetchMock: ReturnType<typeof vi.fn>) {
  vi.stubGlobal('fetch', fetchMock)
  return createHttpDraftsGateway((input, init) => apiFetch(input, init))
}

function urlsOf(fetchMock: ReturnType<typeof vi.fn>): string[] {
  return fetchMock.mock.calls.map(call => String(call[0]))
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('AUT-01 kreiranje nacrta i CSRF zaštita (SEC-03)', () => {
  it('POST bez tokena se jednom ponavlja sa novim tokenom, a telo ostaje isto', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      if (String(input) === CSRF_TOKEN_URL) return jsonResponse({ token: FRESH_TOKEN })
      const headers = (init?.headers ?? {}) as Record<string, string>
      return headers[CSRF_HEADER] === FRESH_TOKEN
        ? jsonResponse(serverDraft, 201)
        : jsonResponse({ code: 'csrf_invalid' }, 403)
    })

    const result = await gatewayOver(fetchMock).create(newDraft)

    expect(result).toMatchObject({ ok: true, value: { id: serverDraft.id } })
    expect(urlsOf(fetchMock)).toEqual([DRAFTS_PATH, CSRF_TOKEN_URL, DRAFTS_PATH])
    const retried = fetchMock.mock.calls[2][1] as RequestInit
    expect((retried.headers as Record<string, string>)[CSRF_HEADER]).toBe(FRESH_TOKEN)
    expect(JSON.parse(String(retried.body))).toEqual(newDraft)
  })

  it('ako server i posle novog tokena odbija zahtev, ponavlja se samo jednom i vraća se neuspeh', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => (
      String(input) === CSRF_TOKEN_URL
        ? jsonResponse({ token: FRESH_TOKEN })
        : jsonResponse({ code: 'csrf_invalid' }, 403)
    ))

    const result = await gatewayOver(fetchMock).create(newDraft)

    expect(result).toEqual({
      ok: false,
      failure: { status: 403, message: 'Nemate pravo da radite sa nacrtima zadataka.' },
    })
    expect(urlsOf(fetchMock)).toEqual([DRAFTS_PATH, CSRF_TOKEN_URL, DRAFTS_PATH])
  })

  it('čitanje liste ne traži CSRF token', async () => {
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, _init?: RequestInit) => (
      jsonResponse({ drafts: [serverDraft], correlationId: 'abc' })
    ))

    const result = await gatewayOver(fetchMock).list()

    expect(result.ok).toBe(true)
    expect(urlsOf(fetchMock)).toEqual([DRAFTS_PATH])
    const init = fetchMock.mock.calls[0][1] as RequestInit
    expect(init.headers).toBeUndefined()
  })
})
