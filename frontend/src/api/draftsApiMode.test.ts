import { afterEach, describe, expect, it, vi } from 'vitest'
import { isDraftsApiEnabled } from './draftsApiMode'

afterEach(() => {
  vi.unstubAllEnvs()
})

describe('AUT-01 prekidač serverskog režima', () => {
  it('serverski režim se uključuje samo sa VITE_DRAFTS_API=true', () => {
    expect(isDraftsApiEnabled()).toBe(false)

    vi.stubEnv('VITE_DRAFTS_API', 'false')
    expect(isDraftsApiEnabled()).toBe(false)

    vi.stubEnv('VITE_DRAFTS_API', 'true')
    expect(isDraftsApiEnabled()).toBe(true)
  })
})
