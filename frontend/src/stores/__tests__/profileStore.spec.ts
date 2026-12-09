import { beforeEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import {
  USER_NAME_MAX_LENGTH,
  USER_NAME_STORAGE_KEY,
  normalizeUserName,
  useProfileStore,
} from '../profile'

describe('profile store', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
  })

  it('starts with no name', () => {
    const store = useProfileStore()

    expect(store.userName).toBe('')
    expect(store.hasName).toBe(false)
  })

  it('trims the name and persists it', () => {
    const store = useProfileStore()

    store.setUserName('  Alex  ')

    expect(store.userName).toBe('Alex')
    expect(store.hasName).toBe(true)
    expect(localStorage.getItem(USER_NAME_STORAGE_KEY)).toBe('Alex')
  })

  it('cuts the name to 40 characters', () => {
    const store = useProfileStore()

    store.setUserName('x'.repeat(60))

    expect(store.userName).toHaveLength(USER_NAME_MAX_LENGTH)
    expect(localStorage.getItem(USER_NAME_STORAGE_KEY)).toBe('x'.repeat(40))
  })

  it('keeps hostile text literally (it is never markup)', () => {
    const store = useProfileStore()

    store.setUserName('<img src=x onerror=alert(1)>')

    expect(store.userName).toBe('<img src=x onerror=alert(1)>')
  })

  it('reads the stored name back', () => {
    localStorage.setItem(USER_NAME_STORAGE_KEY, 'Dana')
    const store = useProfileStore()

    expect(store.userName).toBe('Dana')
  })

  it('clears the name and its storage', () => {
    const store = useProfileStore()
    store.setUserName('Alex')

    store.clearUserName()

    expect(store.userName).toBe('')
    expect(store.hasName).toBe(false)
    expect(localStorage.getItem(USER_NAME_STORAGE_KEY)).toBeNull()
  })

  it('treats a blank name as no name', () => {
    const store = useProfileStore()

    store.setUserName('   ')

    expect(store.userName).toBe('')
    expect(localStorage.getItem(USER_NAME_STORAGE_KEY)).toBeNull()
  })
})

describe('normalizeUserName', () => {
  it('trims, cuts and handles null', () => {
    expect(normalizeUserName(null)).toBe('')
    expect(normalizeUserName('  A ')).toBe('A')
    expect(normalizeUserName('y'.repeat(41))).toHaveLength(40)
  })
})
