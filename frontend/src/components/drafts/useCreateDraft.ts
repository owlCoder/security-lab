import { useCallback, useRef, useState } from 'react'
import type { DraftsGateway } from '../../api/draftsGateway'
import type { CreateDraftData } from './DraftTypes'

/**
 * Kreiranje nacrta: stanje slanja, poruka greške i zaštita od duplog slanja.
 * `onCreated` se izvršava dok je slanje još aktivno, pa dugme ostaje onemogućeno do kraja.
 */
export function useCreateDraft(gateway: DraftsGateway, onCreated: () => Promise<void>) {
  const [creating, setCreating] = useState(false)
  const [createError, setCreateError] = useState('')
  const busy = useRef(false)

  /** Vraća true samo kada je server prihvatio nacrt; forma tada sme da obriše polja. */
  const create = useCallback(async (data: CreateDraftData): Promise<boolean> => {
    if (busy.current) return false
    busy.current = true
    setCreating(true)
    setCreateError('')

    const result = await gateway.create(data)
    if (result.ok) {
      await onCreated()
    } else {
      setCreateError(result.failure.message)
    }

    busy.current = false
    setCreating(false)
    return result.ok
  }, [gateway, onCreated])

  const clearError = useCallback(() => setCreateError(''), [])

  return { creating, createError, create, clearError }
}
