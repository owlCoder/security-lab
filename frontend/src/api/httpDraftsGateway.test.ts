import { afterEach, describe, expect, it, vi } from 'vitest'
import { apiFetch } from '../auth/apiClient'
import { createHttpDraftsGateway, DRAFTS_PATH } from './httpDraftsGateway'

const serverDraft = {
  id: '5d2f3f0e-7b1c-4a52-9e0b-1c2d3e4f5a6b',
  labId: '9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d',
  sourceTemplateId: null,
  ownerId: '11111111-1111-1111-1111-111111111111',
  status: 'Draft',
  version: 1,
  title: 'Pristup nastavnika',
  goal: 'Provera prava pristupa',
  type: 'AccessControl',
  correlationId: 'abc',
}

const expectedDraft = {
  id: serverDraft.id,
  title: serverDraft.title,
  goal: serverDraft.goal,
  type: 'AccessControl',
  status: 'Draft',
}

const invalidResponseMessage = 'Server je vratio neočekivan odgovor za nacrte.'
const newDraft = { labId: serverDraft.labId, title: 'Pristup nastavnika', goal: 'Provera prava pristupa', type: 'AccessControl' } as const

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('AUT-01 HTTP gateway za nacrte', () => {
  it('učitava listu kroz zajednički zahtev sesije i prenosi samo prikazana polja', async () => {
    const signal = new AbortController().signal
    const request = vi.fn().mockResolvedValue(jsonResponse({ drafts: [serverDraft], correlationId: 'abc' }))

    const result = await createHttpDraftsGateway(request).list(signal)

    expect(result).toEqual({ ok: true, value: [expectedDraft] })
    expect(request).toHaveBeenCalledExactlyOnceWith(DRAFTS_PATH, { method: 'GET', cache: 'no-store', signal })
  })

  it('pri kreiranju šalje labId i izabrani sadržaj, bez ID-a nacrta, statusa i vlasnika', async () => {
    const request = vi.fn().mockResolvedValue(jsonResponse(serverDraft, 201))

    const result = await createHttpDraftsGateway(request).create(newDraft)

    expect(result).toEqual({ ok: true, value: expectedDraft })
    const [path, init] = request.mock.calls[0]
    expect(path).toBe(DRAFTS_PATH)
    expect(init.method).toBe('POST')
    expect(init.headers).toEqual({ 'Content-Type': 'application/json' })
    expect(JSON.parse(init.body)).toEqual(newDraft)
  })

  it('ne šalje zahtev za kreiranje bez izabranog labId', async () => {
    const request = vi.fn()

    await expect(createHttpDraftsGateway(request).create({
      title: 'Pristup nastavnika', goal: 'Provera prava pristupa', type: 'AccessControl',
    })).resolves.toEqual({
      ok: false,
      failure: { status: 400, message: 'Izaberite laboratoriju za nacrt.' },
    })
    expect(request).not.toHaveBeenCalled()
  })

  it('prosleđuje kolačić sesije i odjavljuje korisnika na 401 preko zajedničkog zahteva', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse({ error: 'unauthenticated' }, 401))
    vi.stubGlobal('fetch', fetchMock)
    const onUnauthorized = vi.fn()
    const request = vi.fn((input: RequestInfo | URL, init?: RequestInit) => apiFetch(input, init, onUnauthorized))

    const result = await createHttpDraftsGateway(request).list()

    expect(result).toEqual({
      ok: false,
      failure: { status: 401, message: 'Sesija je istekla. Prijavite se ponovo.' },
    })
    expect(onUnauthorized).toHaveBeenCalledOnce()
    expect(fetchMock.mock.calls[0][1].credentials).toBe('same-origin')
  })

  it.each([
    [400, 'Podaci nacrta nisu prošli proveru. Proverite naziv, cilj i tip laboratorije.'],
    [422, 'Podaci nacrta nisu prošli proveru. Proverite naziv, cilj i tip laboratorije.'],
    [401, 'Sesija je istekla. Prijavite se ponovo.'],
    [403, 'Nemate pravo da radite sa nacrtima zadataka.'],
    [409, 'Podaci su u međuvremenu izmenjeni. Osvežite prikaz i pokušajte ponovo.'],
    [503, 'Nacrti trenutno nisu dostupni. Pokušajte ponovo.'],
    [500, 'Zahtev za nacrte nije uspeo. Pokušajte ponovo.'],
  ])('HTTP %s se prevodi u našu poruku, bez čitanja teksta sa servera', async (status, message) => {
    const response = jsonResponse({ error: 'private_database_secret', detail: 'private exception' }, status)
    const readJson = vi.spyOn(response, 'json')
    const request = vi.fn().mockResolvedValue(response)
    const gateway = createHttpDraftsGateway(request)

    const listed = await gateway.list()
    const created = await gateway.create(newDraft)

    expect(listed).toEqual({ ok: false, failure: { status, message } })
    expect(created).toEqual({ ok: false, failure: { status, message } })
    expect(message).not.toMatch(/private|secret|exception/)
    expect(readJson).not.toHaveBeenCalled()
  })

  it('mrežni prekid se vraća kao neuspeh, bez odbijanja promise-a i bez teksta izuzetka', async () => {
    const request = vi.fn().mockRejectedValue(new TypeError('private network exception'))
    const gateway = createHttpDraftsGateway(request)

    await expect(gateway.list()).resolves.toEqual({
      ok: false,
      failure: { status: 0, message: 'Server nije dostupan. Proverite vezu i pokušajte ponovo.' },
    })
    await expect(gateway.create(newDraft)).resolves.toMatchObject({ ok: false, failure: { status: 0 } })
  })

  it.each([
    null,
    {},
    { drafts: 'nije lista' },
    { drafts: [{ ...serverDraft, type: 'Nepoznat' }] },
    { drafts: [{ ...serverDraft, status: 'Published' }] },
    { drafts: [{ ...serverDraft, id: '' }] },
    { drafts: [{ ...serverDraft, title: 5 }] },
    { drafts: [null] },
  ])('neispravna lista se odbacuje bez korišćenja njenog sadržaja', async body => {
    const request = vi.fn().mockResolvedValue(jsonResponse(body))

    await expect(createHttpDraftsGateway(request).list()).resolves.toEqual({
      ok: false,
      failure: { status: 200, message: invalidResponseMessage },
    })
  })

  it('kreiranje bez statusa 201 ili sa neispravnim nacrtom se odbacuje', async () => {
    const wrongStatus = vi.fn().mockResolvedValue(jsonResponse(serverDraft, 200))
    const wrongBody = vi.fn().mockResolvedValue(jsonResponse({ ...serverDraft, type: 'Nepoznat' }, 201))

    await expect(createHttpDraftsGateway(wrongStatus).create(newDraft)).resolves.toMatchObject({
      ok: false, failure: { message: invalidResponseMessage },
    })
    await expect(createHttpDraftsGateway(wrongBody).create(newDraft)).resolves.toMatchObject({
      ok: false, failure: { message: invalidResponseMessage },
    })
  })

  it('JSON koji se ne može pročitati se odbacuje', async () => {
    const request = vi.fn().mockResolvedValue(new Response('private invalid response', { status: 200 }))

    await expect(createHttpDraftsGateway(request).list()).resolves.toEqual({
      ok: false,
      failure: { status: 200, message: invalidResponseMessage },
    })
  })
})
