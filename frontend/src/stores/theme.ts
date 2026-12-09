import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { readStoredString, writeStoredString } from './storage'

/** What the user picked: follow the machine, or one fixed theme. */
export type ThemeChoice = 'system' | 'periwinkle' | 'warm' | 'dark'

/** The theme actually applied to <html data-theme>. */
export type ResolvedTheme = 'periwinkle' | 'warm' | 'dark'

export const THEME_CHOICES: ThemeChoice[] = ['system', 'periwinkle', 'warm', 'dark']

export const THEME_STORAGE_KEY = 'pe.theme'

export const DARK_MEDIA_QUERY = '(prefers-color-scheme: dark)'

function isThemeChoice(value: string | null): value is ThemeChoice {
  return value !== null && (THEME_CHOICES as string[]).includes(value)
}

/** The dark-mode media query, or null in an environment without matchMedia (SSR, old jsdom). */
function darkMediaQuery(): MediaQueryList | null {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return null
  }
  return window.matchMedia(DARK_MEDIA_QUERY)
}

/**
 * The theme store (design-tracking.md section 5):
 *
 * - `choice` is the user's setting (`system` by default), persisted in localStorage `pe.theme`.
 * - `resolved` is the theme applied to <html data-theme>: `system` follows
 *   `prefers-color-scheme` (light gives periwinkle, dark gives dark) and tracks live changes.
 */
export const useThemeStore = defineStore('theme', () => {
  const stored = readStoredString(THEME_STORAGE_KEY)
  const choice = ref<ThemeChoice>(isThemeChoice(stored) ? stored : 'system')

  const media = darkMediaQuery()
  const systemDark = ref(media?.matches === true)

  const resolved = computed<ResolvedTheme>(() => {
    if (choice.value !== 'system') {
      return choice.value
    }
    return systemDark.value ? 'dark' : 'periwinkle'
  })

  function apply(): void {
    if (typeof document !== 'undefined') {
      document.documentElement.dataset.theme = resolved.value
    }
  }

  function setChoice(next: ThemeChoice): void {
    choice.value = next
    writeStoredString(THEME_STORAGE_KEY, next)
    apply()
  }

  // Follow the machine while it is running: a live change of prefers-color-scheme.
  function onSystemChange(event: MediaQueryListEvent): void {
    systemDark.value = event.matches
    apply()
  }

  if (media) {
    if (typeof media.addEventListener === 'function') {
      media.addEventListener('change', onSystemChange)
    } else if (typeof media.addListener === 'function') {
      media.addListener(onSystemChange)
    }
  }

  apply()

  return { choice, resolved, systemDark, setChoice }
})
