/**
 * The untrusted-content guard: every email, summary, action item and draft is data, so no
 * component may inject it as markup. This scan of `src/` fails if any file contains `v-html` or
 * `innerHTML`, the two ways to do that by accident.
 *
 * The sources are read with `import.meta.glob(..., { query: '?raw' })`, so no Node file API (and
 * no Node types) are needed. Test files are skipped: they legitimately contain those strings as
 * hostile samples (the render tests assert that `<img onerror>` and `<script>` stay text). The scan
 * is checked for being non-vacuous (it must see the real source files) and the matcher is checked
 * on a sample.
 */
import { describe, expect, it } from 'vitest'

const FORBIDDEN = ['v-html', 'innerhtml'] as const

const sources = import.meta.glob('../../**/*.{ts,vue,js}', {
  query: '?raw',
  import: 'default',
  eager: true,
}) as Record<string, string>

/** True when a file's text contains a forbidden markup injection (case-insensitive). */
function firstViolation(text: string): string | null {
  // Comments are stripped first: prose that explains the rule ("never `v-html`") is not a use.
  const lower = text
    .replace(/<!--[\s\S]*?-->/g, '')
    .replace(/\/\*[\s\S]*?\*\//g, '')
    .replace(/^\s*\/\/.*$/gm, '')
    .toLowerCase()
  return FORBIDDEN.find((pattern) => lower.includes(pattern)) ?? null
}

function isSkipped(path: string): boolean {
  return path.includes('/__tests__/') || path.endsWith('.spec.ts') || path.endsWith('.d.ts')
}

describe('untrusted content guard', () => {
  it('no source file under src/ contains v-html or innerHTML', () => {
    const files = Object.entries(sources).filter(([path]) => !isSkipped(path))

    // The scan must actually see the views, or a broken pattern would make it pass vacuously.
    expect(files.some(([path]) => path.endsWith('/views/email/EmailDetailView.vue'))).toBe(true)
    // Calendar event text is untrusted too: its views and editor are covered by the same scan.
    expect(files.some(([path]) => path.endsWith('/views/calendar/CalendarEventView.vue'))).toBe(true)
    expect(files.some(([path]) => path.endsWith('/components/calendar/EventProposalEditor.vue'))).toBe(true)
    // The dashboard renders task titles and AI text too: its view, store and client are covered.
    expect(files.some(([path]) => path.endsWith('/views/dashboard/DashboardView.vue'))).toBe(true)
    expect(files.some(([path]) => path.endsWith('/stores/dashboard.ts'))).toBe(true)
    expect(files.some(([path]) => path.endsWith('/services/dashboardApi.ts'))).toBe(true)
    // Memory notes and the formatted assistant chat are model/user text too.
    expect(files.some(([path]) => path.endsWith('/views/memory/MemoryView.vue'))).toBe(true)
    expect(files.some(([path]) => path.endsWith('/services/memoryApi.ts'))).toBe(true)
    expect(files.some(([path]) => path.endsWith('/assistant/formatChat.ts'))).toBe(true)
    expect(files.some(([path]) => path.endsWith('/components/assistant/ChatMessage.vue'))).toBe(true)
    expect(files.length).toBeGreaterThan(10)

    const violations = files
      .map(([path, text]) => ({ path, violation: firstViolation(text) }))
      .filter((result) => result.violation !== null)
      .map((result) => `${result.path}: '${result.violation}'`)

    expect(violations, `Markup injection found:\n${violations.join('\n')}`).toEqual([])
  })

  it.each([
    ['<p v-html="email.bodyText" />'],
    ['element.innerHTML = message.subject'],
    ['<div v-html="summary"></div>'],
  ])('the matcher catches %s', (sample) => {
    expect(firstViolation(sample)).not.toBeNull()
  })

  it('the matcher accepts safe interpolation and a comment about the rule', () => {
    expect(firstViolation('<p class="whitespace-pre-wrap">{{ email.bodyText }}</p>')).toBeNull()
    expect(firstViolation('<!-- never use v-html here --><p>{{ text }}</p>')).toBeNull()
    expect(firstViolation('// innerHTML would be unsafe\nconst x = 1')).toBeNull()
  })
})
