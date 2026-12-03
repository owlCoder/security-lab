import { afterEach, describe, expect, it, vi } from 'vitest'
import { createLocalDraftsGateway } from './localDraftsGateway'
import type { Draft } from '../components/drafts/DraftTypes'

afterEach(() => {
  vi.unstubAllGlobals()
})

function stubBrowserApis() {
  let counter = 0
  const fetchSpy = vi.fn()
  vi.stubGlobal('fetch', fetchSpy)
  vi.stubGlobal('crypto', { randomUUID: () => `local-${++counter}` })
  return fetchSpy
}

async function listed(gateway: ReturnType<typeof createLocalDraftsGateway>): Promise<Draft[]> {
  const result = await gateway.list()
  return result.ok ? result.value : []
}

describe('AUT-01 demo gateway', () => {
  it('kaže da se nacrti ne čuvaju na serveru', () => {
    expect(createLocalDraftsGateway().persistsOnServer).toBe(false)
  })

  it('kreira nacrt sa novim ID-jem i statusom Draft i vraća ga u listi', async () => {
    stubBrowserApis()
    const gateway = createLocalDraftsGateway()

    const created = await gateway.create({ title: 'Prvi', goal: 'Cilj', type: 'LogAnalysis' })

    const expected = { id: 'local-1', title: 'Prvi', goal: 'Cilj', type: 'LogAnalysis', status: 'Draft' }
    expect(created).toEqual({ ok: true, value: expected })
    expect(await listed(gateway)).toEqual([expected])
  })

  it('izmena vraćenih objekata ne menja stanje gateway-a', async () => {
    stubBrowserApis()
    const gateway = createLocalDraftsGateway()
    const created = await gateway.create({ title: 'Prvi', goal: '', type: 'AccessControl' })

    if (created.ok) created.value.title = 'Izmenjeno'
    ;(await listed(gateway))[0].title = 'Izmenjeno'

    expect((await listed(gateway))[0].title).toBe('Prvi')
  })

  it('ne šalje nijedan zahtev serveru', async () => {
    const fetchSpy = stubBrowserApis()
    const gateway = createLocalDraftsGateway()

    await gateway.create({ title: 'Prvi', goal: '', type: 'AccessControl' })
    await gateway.list()

    expect(fetchSpy).not.toHaveBeenCalled()
  })
})
