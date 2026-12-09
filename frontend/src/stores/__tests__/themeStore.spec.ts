import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { DARK_MEDIA_QUERY, THEME_STORAGE_KEY, useThemeStore } from '../theme'

/** A controllable matchMedia: `setMatches` fires a live "change" event like a browser would. */
function installMatchMedia(initialMatches: boolean) {
  const listeners = new Set<(event: MediaQueryListEvent) => void>()
  const query = {
    matches: initialMatches,
    media: DARK_MEDIA_QUERY,
    onchange: null,
    addEventListener: (_type: string, listener: (event: MediaQueryListEvent) => void) => {
      listeners.add(listener)
    },
    removeEventListener: (_type: string, listener: (event: MediaQueryListEvent) => void) => {
      listeners.delete(listener)
    },
    addListener: (listener: (event: MediaQueryListEvent) => void) => listeners.add(listener),
    removeListener: (listener: (event: MediaQueryListEvent) => void) => listeners.delete(listener),
    dispatchEvent: () => true,
  }

  const matchMedia = vi.fn((media: string) => {
    expect(media).toBe(DARK_MEDIA_QUERY)
    return query as unknown as MediaQueryList
  })
  vi.stubGlobal('matchMedia', matchMedia)
  window.matchMedia = matchMedia

  return {
    matchMedia,
    setMatches(matches: boolean) {
      query.matches = matches
      for (const listener of listeners) {
        listener({ matches } as MediaQueryListEvent)
      }
    },
    listenerCount: () => listeners.size,
  }
}

describe('theme store', () => {
  beforeEach(() => {
    localStorage.clear()
    document.documentElement.removeAttribute('data-theme')
    setActivePinia(createPinia())
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('defaults to system and resolves a light machine to periwinkle', () => {
    installMatchMedia(false)
    const store = useThemeStore()

    expect(store.choice).toBe('system')
    expect(store.resolved).toBe('periwinkle')
    expect(document.documentElement.dataset.theme).toBe('periwinkle')
  })

  it('resolves a dark machine to the dark theme', () => {
    installMatchMedia(true)
    const store = useThemeStore()

    expect(store.resolved).toBe('dark')
    expect(document.documentElement.dataset.theme).toBe('dark')
  })

  it('follows a live prefers-color-scheme change while on system', () => {
    const media = installMatchMedia(false)
    const store = useThemeStore()
    expect(store.resolved).toBe('periwinkle')

    media.setMatches(true)
    expect(store.resolved).toBe('dark')
    expect(document.documentElement.dataset.theme).toBe('dark')

    media.setMatches(false)
    expect(store.resolved).toBe('periwinkle')
    expect(document.documentElement.dataset.theme).toBe('periwinkle')
  })

  it('keeps an explicit choice over the machine and persists it', () => {
    const media = installMatchMedia(true)
    const store = useThemeStore()

    store.setChoice('warm')

    expect(store.resolved).toBe('warm')
    expect(document.documentElement.dataset.theme).toBe('warm')
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe('warm')

    // A live system change does not override an explicit choice.
    media.setMatches(false)
    expect(store.resolved).toBe('warm')
  })

  it('reads the persisted choice back', () => {
    localStorage.setItem(THEME_STORAGE_KEY, 'dark')
    installMatchMedia(false)
    const store = useThemeStore()

    expect(store.choice).toBe('dark')
    expect(document.documentElement.dataset.theme).toBe('dark')
  })

  it('ignores an unknown stored value and stays on system', () => {
    localStorage.setItem(THEME_STORAGE_KEY, 'neon')
    installMatchMedia(false)
    const store = useThemeStore()

    expect(store.choice).toBe('system')
    expect(store.resolved).toBe('periwinkle')
  })

  it('works without matchMedia (no crash, periwinkle)', () => {
    vi.stubGlobal('matchMedia', undefined)
    const store = useThemeStore()

    expect(store.resolved).toBe('periwinkle')
  })
})
