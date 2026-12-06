import type { DraftsGateway } from '../../api/draftsGateway'
import { useCreateDraft } from './useCreateDraft'
import { useDraftList } from './useDraftList'

/** Stanje stranice sa nacrtima: lista i kreiranje, uz ponovno učitavanje liste posle kreiranja. */
export function useDrafts(gateway: DraftsGateway) {
  const list = useDraftList(gateway)
  const creator = useCreateDraft(gateway, list.refresh)

  return {
    drafts: list.drafts,
    loadState: list.loadState,
    loadError: list.loadError,
    reload: list.reload,
    creating: creator.creating,
    createError: creator.createError,
    create: creator.create,
    clearCreateError: creator.clearError,
    refresh: list.refresh,
  }
}
