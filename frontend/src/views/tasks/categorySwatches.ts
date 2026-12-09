/**
 * The colour suggestions of the category form.
 *
 * The palette lives in `src/styles/tokens.css` (`--category-swatch-1` … `--category-swatch-8`),
 * the only file allowed to hold hex colours (the guard test in `__tests__/tokens.spec.ts`
 * enforces it). The buttons show the variable; the value sent to the API is the hex the browser
 * resolves it to.
 */
export const CATEGORY_SWATCH_COUNT = 8

export function categorySwatch(index: number): string {
  return `var(--category-swatch-${index + 1})`
}

/** The suggestions as CSS values, in display order. */
export const CATEGORY_SWATCHES = Array.from({ length: CATEGORY_SWATCH_COUNT }, (_, index) =>
  categorySwatch(index),
)

/**
 * The hex value behind a swatch CSS variable (the palette's colour, like #RRGGBB), read from
 * the document. Returns '' when the stylesheet is not loaded (jsdom without CSS).
 */
export function categorySwatchHex(index: number, root: HTMLElement): string {
  if (typeof getComputedStyle !== 'function') {
    return ''
  }
  return getComputedStyle(root).getPropertyValue(`--category-swatch-${index + 1}`).trim()
}
