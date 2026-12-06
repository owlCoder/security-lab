export type LabTemplate = {
  id: string
  name: string
  title: string
  goal: string
  type: string
}

export type LabDraft = {
  id: string
  labId?: string
  sourceTemplateId: string | null
  ownerId: string
  status: string
  version: number
  title: string
  goal: string
  type: string
}

//Telo zahteva za izmenu nacrta: server odlucuje o ID-ju i vlasniku, a expectedVersion je verzija koju je autor poslednju ucitao
export type DraftUpdate = {
  title: string
  goal: string
  type: string
  expectedVersion: number
}