import type { CreateDraftData, Draft } from '../components/drafts/DraftTypes'
import type { DraftsResult } from './draftsResult'

/**
 * Izvor nacrta za stranicu. Implementacije nikad ne odbijaju promise:
 * svaki neuspeh se vraća kao DraftsResult sa neuspehom.
 */
export interface DraftsGateway {
  /** false kada se nacrti ne čuvaju na serveru (demo). */
  readonly persistsOnServer: boolean
  list(signal?: AbortSignal): Promise<DraftsResult<Draft[]>>
  create(data: CreateDraftData, signal?: AbortSignal): Promise<DraftsResult<Draft>>
}
