import { onBeforeUnmount, onMounted, ref } from 'vue'

/**
 * A reactive media query, for the shell's width decisions (design-tracking.md 4.5).
 *
 * The layout itself is CSS; this is only used where the markup must know (the rail mode of the
 * navigation, which decides aria-labels and tooltips). Without matchMedia (tests, SSR) it
 * returns the fallback and never throws.
 */
export function useMediaQuery(query: string, fallback = false) {
  const matches = ref(fallback)

  let media: MediaQueryList | null = null
  const onChange = (event: MediaQueryListEvent) => {
    matches.value = event.matches
  }

  onMounted(() => {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
      return
    }
    media = window.matchMedia(query)
    matches.value = media.matches
    if (typeof media.addEventListener === 'function') {
      media.addEventListener('change', onChange)
    } else if (typeof media.addListener === 'function') {
      media.addListener(onChange)
    }
  })

  onBeforeUnmount(() => {
    if (!media) {
      return
    }
    if (typeof media.removeEventListener === 'function') {
      media.removeEventListener('change', onChange)
    } else if (typeof media.removeListener === 'function') {
      media.removeListener(onChange)
    }
  })

  return matches
}
