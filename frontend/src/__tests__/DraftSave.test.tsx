import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { setFetcher } from '../api/http'
import { draftSaveErrorMessage, updateDraft } from '../api/authoring'
import { searchLabs, type LabSummary } from '../api/labs'
import TemplateDetailPage from '../pages/TemplateDetailPage'
import type { LabDraft, LabTemplate } from '../types/authoring'

// Spisak laboratorija dolazi iz LAB modula; ovde se zamenjuje, a authoring pozivi idu kroz setFetcher.
vi.mock('../api/labs', async importOriginal => {
  const actual = await importOriginal<typeof import('../api/labs')>()
  return { ...actual, searchLabs: vi.fn() }
})
const searchLabsMock = vi.mocked(searchLabs)

const sablon: LabTemplate = { id: 't1', name: 'allow-deny', title: 'Allow / Deny', goal: 'Cilj šablona', type: 'AccessControl' }
const nacrt: LabDraft = {
  id: 'd1', labId: 'l1', sourceTemplateId: 't1', ownerId: 'o1', status: 'Draft', version: 1,
  title: sablon.title, goal: sablon.goal, type: sablon.type,
}
const lab1: LabSummary = { id: 'l1', title: 'Lab jedan', status: 'Draft', createdAt: '2026-01-01T00:00:00Z' }

type Call = { url: string; init?: RequestInit }
const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status })
const bodyOf = (c: Call) => JSON.parse(String(c.init?.body))
const puts = (calls: Call[]) => calls.filter(c => c.init?.method === 'PUT')

// POST (kreiranje) uvek uspeva; za PUT (cuvanje) odgovor zadaje test.
function server(onPut: (c: Call) => Response | Promise<Response>) {
  const calls: Call[] = []
  setFetcher(async (url, init) => {
    calls.push({ url, init })
    return init?.method === 'PUT' ? onPut({ url, init }) : json(201, { ...nacrt, correlationId: 'c' })
  })
  return calls
}

async function otvoriNacrt() {
  render(<TemplateDetailPage template={sablon} onBack={() => {}} />)
  await screen.findByRole('option', { name: 'Lab jedan' })
  fireEvent.change(screen.getByLabelText('Laboratorija'), { target: { value: 'l1' } })
  await act(async () => { fireEvent.click(screen.getByText('Kreiraj zadatak iz šablona')) })
  await screen.findByRole('status')
}

const dugme = () => screen.getByText(/^(Sačuvaj|Čuvanje…)$/) as HTMLButtonElement
const upisi = (labela: string, vrednost: string) =>
  fireEvent.change(screen.getByLabelText(labela), { target: { value: vrednost } })
const sacuvaj = () => act(async () => { fireEvent.click(dugme()) })

beforeEach(() => {
  searchLabsMock.mockReset()
  searchLabsMock.mockResolvedValue({ kind: 'ok', items: [lab1], truncated: false })
})
afterEach(cleanup)

describe('API klijent za cuvanje nacrta (AUT-01 PUT)', () => {
  it('updateDraft salje PUT na adresu nacrta sa telom { title, goal, type, expectedVersion }', async () => {
    const calls = server(() => json(200, { ...nacrt, version: 2 }))
    const r = await updateDraft('d1', { title: 'N', goal: 'C', type: 'AccessControl', expectedVersion: 1 })
    expect(calls[0].url).toBe('/api/authoring/drafts/d1')
    expect(calls[0].init?.method).toBe('PUT')
    expect(bodyOf(calls[0])).toEqual({ title: 'N', goal: 'C', type: 'AccessControl', expectedVersion: 1 })
    expect(r.ok).toBe(true)
    if (r.ok) expect(r.data.version).toBe(2)
  })

  it('enkoduje ID nacrta u putanji', async () => {
    const calls = server(() => json(200, nacrt))
    await updateDraft('../x', { title: 'N', goal: 'C', type: 'AccessControl', expectedVersion: 1 })
    expect(calls[0].url).toBe('/api/authoring/drafts/..%2Fx')
  })

  it.each([
    [400, 'invalid_request', 'Naslov ili cilj nisu ispravni'],
    [401, 'unauthenticated', 'Niste prijavljeni.'],
    [403, 'forbidden', 'Nemate pravo da menjate'],
    [404, 'draft_not_found', 'Zadatak više ne postoji.'],
    [409, 'conflict', 'u međuvremenu izmenjen'],
    [409, 'draft_not_editable', 'više nije moguće menjati'],
  ])('draftSaveErrorMessage za status %i i kod %s', (status, code, deo) => {
    expect(draftSaveErrorMessage({ status, code, message: 'x' })).toContain(deo)
  })

  it('draftSaveErrorMessage za ostale statuse vraca poruku iz greske', () => {
    expect(draftSaveErrorMessage({ status: 500, code: 'http_500', message: 'Došlo je do greške.' }))
      .toBe('Došlo je do greške.')
  })
})

describe('TemplateDetailPage: Sacuvaj', () => {
  it('dok nema unosa dugme je onemoguceno i ne salje zahtev', async () => {
    const calls = server(() => json(200, nacrt))
    await otvoriNacrt()
    expect(dugme().disabled).toBe(true)
    fireEvent.click(dugme())
    expect(puts(calls)).toHaveLength(0)
    upisi('Naslov', '   ')
    expect(dugme().disabled).toBe(true)
  })

  it('posle unosa dugme je aktivno, cuva PUT-om i prikazuje uspeh sa novom verzijom', async () => {
    const calls = server(() => json(200, { ...nacrt, title: 'Moj naslov', goal: 'Moj cilj', version: 2, correlationId: 'c' }))
    await otvoriNacrt()
    upisi('Naslov', 'Moj naslov')
    upisi('Cilj', 'Moj cilj')
    expect(dugme().disabled).toBe(false)
    await sacuvaj()

    expect(puts(calls)).toHaveLength(1)
    expect(calls.at(-1)!.url).toBe('/api/authoring/drafts/d1')
    expect(bodyOf(calls.at(-1)!)).toEqual({ title: 'Moj naslov', goal: 'Moj cilj', type: 'AccessControl', expectedVersion: 1 })
    expect(screen.getByText('Sačuvano.')).toBeTruthy()
    expect(screen.getByText(/Verzija: 2/)).toBeTruthy()
  })

  it('telo nosi samo title, goal, type i expectedVersion (bez ID-ja, vlasnika i statusa)', async () => {
    const calls = server(() => json(200, { ...nacrt, version: 2 }))
    await otvoriNacrt()
    upisi('Naslov', 'N')
    await sacuvaj()
    expect(Object.keys(bodyOf(calls.at(-1)!)).sort()).toEqual(['expectedVersion', 'goal', 'title', 'type'])
  })

  it('prazno polje znaci ostavi trenutnu vrednost: menja se samo ono sto je uneto', async () => {
    const calls = server(() => json(200, { ...nacrt, title: 'Samo naslov', version: 2 }))
    await otvoriNacrt()
    upisi('Naslov', 'Samo naslov')
    await sacuvaj()
    expect(bodyOf(calls.at(-1)!)).toMatchObject({ title: 'Samo naslov', goal: 'Cilj šablona' })
  })

  it('drugo cuvanje salje novu verziju (expectedVersion: 2)', async () => {
    let verzija = 1
    const calls = server(() => json(200, { ...nacrt, version: ++verzija }))
    await otvoriNacrt()
    upisi('Naslov', 'Prvi')
    await sacuvaj()
    upisi('Naslov', 'Drugi')
    await sacuvaj()
    const slanja = puts(calls).map(bodyOf)
    expect(slanja[0].expectedVersion).toBe(1)
    expect(slanja[1].expectedVersion).toBe(2)
    expect(screen.getByText(/Verzija: 3/)).toBeTruthy()
  })

  it('dvostruki klik salje samo jedan zahtev', async () => {
    let pusti!: () => void
    const kapija = new Promise<void>(resolve => { pusti = resolve })
    const calls = server(async () => { await kapija; return json(200, { ...nacrt, version: 2 }) })
    await otvoriNacrt()
    upisi('Naslov', 'N')
    const d = dugme()
    fireEvent.click(d)
    fireEvent.click(d)
    expect(d.disabled).toBe(true)
    expect(screen.getByText('Čuvanje…')).toBeTruthy()
    expect(puts(calls)).toHaveLength(1)
    await act(async () => { pusti() })
    expect(await screen.findByText('Sačuvano.')).toBeTruthy()
    expect(puts(calls)).toHaveLength(1)
  })

  it.each([
    [400, 'invalid_request', 'Naslov ili cilj nisu ispravni'],
    [401, 'unauthenticated', 'Niste prijavljeni.'],
    [403, 'forbidden', 'Nemate pravo da menjate'],
    [404, 'draft_not_found', 'Zadatak više ne postoji.'],
    [409, 'conflict', 'u međuvremenu izmenjen'],
    [409, 'draft_not_editable', 'više nije moguće menjati'],
  ])('greska %i (%s) prikazuje poruku, bez uspeha, a unos ostaje', async (status, kod, deo) => {
    server(() => json(status, { error: kod, correlationId: 'c' }))
    await otvoriNacrt()
    upisi('Naslov', 'Moj naslov')
    await sacuvaj()
    expect((await screen.findByRole('alert')).textContent).toContain(deo)
    expect(screen.queryByText('Sačuvano.')).toBeNull()
    expect((screen.getByLabelText('Naslov') as HTMLInputElement).value).toBe('Moj naslov')
    expect(dugme().disabled).toBe(false)
  })

  it('mrezna greska pri cuvanju prikazuje poruku i ne prikazuje uspeh', async () => {
    setFetcher(async (_url, init) => {
      if (init?.method === 'PUT') throw new TypeError('offline')
      return json(201, { ...nacrt, correlationId: 'c' })
    })
    await otvoriNacrt()
    upisi('Naslov', 'N')
    await sacuvaj()
    expect(await screen.findByRole('alert')).toBeTruthy()
    expect(screen.queryByText('Sačuvano.')).toBeNull()
  })

  it('Kreiraj jos jedan brise poruke o cuvanju', async () => {
    server(() => json(200, { ...nacrt, version: 2 }))
    await otvoriNacrt()
    upisi('Naslov', 'N')
    await sacuvaj()
    expect(screen.getByText('Sačuvano.')).toBeTruthy()
    fireEvent.click(screen.getByText('Kreiraj još jedan'))
    expect(screen.queryByText('Sačuvano.')).toBeNull()
  })

  it('naslov sa HTML-om prikazuje se kao tekst (SEC-05)', async () => {
    const opasan = '<img src=x onerror=alert(1)>'
    server(() => json(200, { ...nacrt, title: opasan, version: 2 }))
    await otvoriNacrt()
    upisi('Naslov', opasan)
    await sacuvaj()
    expect(document.querySelector('img')).toBeNull()
    expect((screen.getByLabelText('Naslov') as HTMLInputElement).placeholder).toBe(opasan)
  })
})