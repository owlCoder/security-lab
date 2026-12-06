import { describe, expect, it } from 'vitest'
import { parseDraft, parseDraftList } from './draftParser'

const valid = {
  id: 'draft-1',
  ownerId: 'owner-1',
  status: 'InReview',
  version: 3,
  title: 'Naslov',
  goal: '',
  type: 'ThreatModel',
}

describe('AUT-01 parsiranje nacrta sa servera', () => {
  it('uzima samo polja koja ekran prikazuje', () => {
    expect(parseDraft(valid)).toEqual({
      id: 'draft-1', title: 'Naslov', goal: '', type: 'ThreatModel', status: 'InReview',
    })
  })

  it.each([
    ['nije objekat', 'tekst'],
    ['niz umesto objekta', []],
    ['prazan ID', { ...valid, id: '  ' }],
    ['ID nije tekst', { ...valid, id: 7 }],
    ['naslov nije tekst', { ...valid, title: null }],
    ['cilj nije tekst', { ...valid, goal: undefined }],
    ['nepoznat tip', { ...valid, type: 'Nepoznat' }],
    ['status koji ne postoji na nacrtu', { ...valid, status: 'Published' }],
  ])('odbacuje nacrt: %s', (_name, value) => {
    expect(parseDraft(value)).toBeNull()
  })

  it('lista se čita iz polja drafts', () => {
    expect(parseDraftList({ drafts: [valid, { ...valid, id: 'draft-2' }] })).toHaveLength(2)
    expect(parseDraftList({ drafts: [] })).toEqual([])
  })

  it.each([null, {}, [], { drafts: {} }])('odbacuje listu bez niza drafts: %j', body => {
    expect(parseDraftList(body)).toBeNull()
  })

  it('jedan neispravan nacrt odbacuje celu listu', () => {
    expect(parseDraftList({ drafts: [valid, { ...valid, id: '' }] })).toBeNull()
  })
})
