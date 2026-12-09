import { describe, expect, it } from 'vitest'

/**
 * The token guard (design-tracking.md 7): components use only tokens, never raw colours.
 * It scans src/**\/*.{vue,ts,css} and fails on a hex colour outside src/styles/tokens.css.
 * Test files are excluded (they hold synthetic data such as a category colour).
 *
 * The files are loaded with Vite's `import.meta.glob` as raw text, so the test needs no Node
 * file system access.
 */

const TOKENS_FILE = 'styles/tokens.css'

/**
 * A raw Tailwind palette colour class (design-tracking.md 7): `bg-slate-100`, `text-white`,
 * `border-red-300`, `divide-slate-100`, `hover:bg-emerald-50`, ... They ignore the theme, so a
 * Dark-theme card would stay white. The prefix list covers every colour-carrying utility.
 */
const PALETTE_CLASS =
  /\b(?:bg|text|border|ring|outline|divide|from|to|via|fill|stroke|accent|placeholder)-(?:slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose)-\d{2,3}\b|\b(?:bg|text|border)-(?:white|black)\b/g

const sources = import.meta.glob(['../**/*.vue', '../**/*.ts', '../**/*.css'], {
  query: '?raw',
  import: 'default',
  eager: true,
}) as Record<string, string>
// #RGB, #RRGGBB and #RRGGBBAA, as a whole colour (not part of a word or an entity like &#123;).
const HEX_COLOUR = /(^|[^&\w])#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})(?![\w])/g

function isTestFile(path: string): boolean {
  return path.split('/').includes('__tests__') || /\.(spec|test)\.ts$/.test(path)
}

function hexColoursIn(text: string): string[] {
  const found: string[] = []
  for (const match of text.matchAll(HEX_COLOUR)) {
    const line = text.slice(0, match.index).split('\n').length
    found.push(`${match[2]} (line ${line})`)
  }
  return found
}

function paletteClassesIn(text: string): string[] {
  const found: string[] = []
  for (const match of text.matchAll(PALETTE_CLASS)) {
    const line = text.slice(0, match.index).split('\n').length
    found.push(`${match[0]} (line ${line})`)
  }
  return found
}

/** The declarations of one theme block: from its selector to the closing brace. */
function themeBlock(tokens: string, selector: string): string {
  const start = tokens.indexOf(selector)
  expect(start).toBeGreaterThanOrEqual(0)
  return tokens.slice(start, tokens.indexOf('}', start))
}

describe('token guard', () => {
  const files = Object.entries(sources).filter(
    ([path]) => !isTestFile(path) && !path.endsWith(TOKENS_FILE),
  )

  it('scans the source files (the guard is not silently empty)', () => {
    expect(files.some(([path]) => path.endsWith('.vue'))).toBe(true)
    expect(files.some(([path]) => path.endsWith('.css'))).toBe(true)
  })

  it('has no hex colour outside src/styles/tokens.css', () => {
    const offenders = files
      .map(([path, text]) => ({ file: path, colours: hexColoursIn(text) }))
      .filter((entry) => entry.colours.length > 0)

    expect(offenders).toEqual([])
  })

  it('has no Tailwind palette colour class', () => {
    const offenders = files
      .filter(([path]) => path.endsWith('.vue') || path.endsWith('.ts'))
      .map(([path, text]) => ({ file: path, classes: paletteClassesIn(text) }))
      .filter((entry) => entry.classes.length > 0)

    expect(offenders).toEqual([])
  })

  it('keeps the palette in the tokens file', () => {
    const entry = Object.entries(sources).find(([path]) => path.endsWith(TOKENS_FILE))
    expect(entry).toBeDefined()
    const tokens = entry![1]

    expect(tokens).toMatch(/--primary:\s*#/)
    expect(tokens).toMatch(/--bg:\s*#/)
  })

  it('sets color-scheme per theme so native controls follow it', () => {
    const tokens = Object.entries(sources).find(([path]) => path.endsWith(TOKENS_FILE))![1]

    expect(themeBlock(tokens, ":root[data-theme='dark']")).toMatch(/color-scheme:\s*dark/)
    expect(themeBlock(tokens, ":root[data-theme='periwinkle']")).toMatch(/color-scheme:\s*light/)
    expect(themeBlock(tokens, ":root[data-theme='warm']")).toMatch(/color-scheme:\s*light/)
  })
})
