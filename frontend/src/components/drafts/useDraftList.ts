import { useCallback, useEffect, useState } from 'react'
import type { DraftsGateway } from '../../api/draftsGateway'
import type { DraftsResult } from '../../api/draftsResult'
import type { Draft } from './DraftTypes'

export type LoadState = 'loading' | 'ready' | 'error'

/** Učitavanje liste nacrta: prvo učitavanje, ponovni pokušaj i tiho osvežavanje. */
export function useDraftList(gateway: DraftsGateway) {
  const [drafts, setDrafts] = useState<Draft[]>([])
  const [loadState, setLoadState] = useState<LoadState>('loading')
  const [loadError, setLoadError] = useState('')

  const show = useCallback((result: DraftsResult<Draft[]>) => {
    if (result.ok) {
      setDrafts(result.value)
      setLoadState('ready')
      return
    }
    setLoadError(result.failure.message)
    setLoadState('error')
  }, [])

  const load = useCallback(async (signal?: AbortSignal) => {
    setLoadState('loading')
    setLoadError('')
    const result = await gateway.list(signal)
    if (!signal?.aborted) show(result)
  }, [gateway, show])

  // Osvežavanje posle kreiranja ne prikazuje stanje učitavanja, da lista ne treperi.
  const refresh = useCallback(async () => {
    show(await gateway.list())
  }, [gateway, show])

  useEffect(() => {
    const controller = new AbortController()
    void load(controller.signal)
    return () => controller.abort()
  }, [load])

  const reload = useCallback(() => { void load() }, [load])

  return { drafts, loadState, loadError, reload, refresh }
}
