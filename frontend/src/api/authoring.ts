import { apiRequest, type ApiError, type ApiResult } from './http'
import type { DraftUpdate, LabDraft, LabTemplate } from '../types/authoring'

const base = '/api/authoring'
const enc = encodeURIComponent

type TemplateListResponse = { templates: LabTemplate[]; correlationId: string }

export async function listTemplates(): Promise<ApiResult<LabTemplate[]>> {
  const result = await apiRequest<TemplateListResponse>('GET', `${base}/templates`)
  return result.ok ? { ok: true, data: result.data.templates } : result
}

/**
 * Kopira šablon u novi nacrt za izabranu laboratoriju. Server zahteva labId u telu
 * (postojeći LAB identifikator); ID nacrta, vlasnika i sadržaj i dalje određuje server.
 */
export function createDraftFromTemplate(templateId: string, labId: string): Promise<ApiResult<LabDraft>> {
  return apiRequest('POST', `${base}/templates/${enc(templateId)}/drafts`, { labId })
}

/**
 * Cuva izmene nacrta (PUT). Server proverava pravo i verziju: ako je nacrt u medjuvremenu izmenjen,
 * vraca 409. Uspesan odgovor nosi novu verziju, koju treba zapamtiti za sledece cuvanje.
 */
export function updateDraft(draftId: string, update: DraftUpdate): Promise<ApiResult<LabDraft>> {
  return apiRequest('PUT', `${base}/drafts/${enc(draftId)}`, update)
}

export function authoringErrorMessage(error: ApiError): string {
  switch (error.status) {
    case 400: return 'Zahtev nije ispravan. Izaberite laboratoriju i pokušajte ponovo.'
    case 401: return 'Niste prijavljeni.'
    case 403: return 'Samo autori mogu da kreiraju zadatke iz šablona.'
    case 404:
      return error.code === 'laboratory_not_found'
        ? 'Laboratorija ne postoji ili nemate pravo da je koristite.'
        : 'Šablon ne postoji.'
    case 409: return 'Za ovu laboratoriju već postoji nacrt. Izaberite drugu laboratoriju.'
    default: return error.message
  }
}

export function draftSaveErrorMessage(error: ApiError): string {
  switch (error.status) {
    case 400: return 'Naslov ili cilj nisu ispravni. Proverite unos i pokušajte ponovo.'
    case 401: return 'Niste prijavljeni.'
    case 403: return 'Nemate pravo da menjate ovaj zadatak.'
    case 404: return 'Zadatak više ne postoji.'
    case 409:
      return error.code === 'draft_not_editable'
        ? 'Ovaj zadatak više nije moguće menjati.'
        : 'Zadatak je u međuvremenu izmenjen. Osvežite stranicu i pokušajte ponovo.'
    default: return error.message
  }
}