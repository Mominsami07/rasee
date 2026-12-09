/**
 * A tiny, safe formatter for assistant chat text (B-007).
 *
 * The model writes Markdown, but its text is untrusted: it is parsed into plain data nodes and
 * rendered by Vue templates with interpolation only (no markup is ever injected). Supported:
 * paragraphs and line breaks, `**bold**`, `*italic*` / `_italic_`, `- ` / `* ` bullet lines,
 * `1. ` numbered lines and inline `code`. Anything else, including HTML and an unbalanced `**`,
 * stays literal text.
 *
 * Only assistant messages go through this. A user message is shown exactly as it was typed.
 */

/** One piece of a line, already parsed: a leaf or an emphasis with its own children. */
export type InlineNode =
  | { type: 'text'; text: string }
  | { type: 'bold'; children: InlineNode[] }
  | { type: 'italic'; children: InlineNode[] }
  | { type: 'code'; text: string }
  | { type: 'break' }

/** One block of the answer: a paragraph (with line breaks) or a list. */
export type ChatBlock =
  | { type: 'paragraph'; content: InlineNode[] }
  | { type: 'list'; ordered: boolean; start: number; items: InlineNode[][] }

const BULLET_LINE = /^[-*]\s+(.*)$/
const NUMBERED_LINE = /^(\d+)\.\s+(.*)$/

function isWordCharacter(value: string | undefined): boolean {
  return value !== undefined && /[\p{L}\p{N}]/u.test(value)
}

/**
 * The index of the closing marker, or -1. Empty emphasis is never matched, and `_` only closes
 * between word boundaries, so `snake_case_name` stays text.
 */
function findClosing(input: string, marker: string, from: number): number {
  let index = input.indexOf(marker, from)
  while (index !== -1) {
    const empty = index === from
    const midWord =
      marker === '_' && isWordCharacter(input[index - 1]) && isWordCharacter(input[index + 1])
    if (!empty && !midWord) {
      return index
    }
    index = input.indexOf(marker, index + marker.length)
  }
  return -1
}

/** Parses the inline Markdown of one line into safe nodes (recursive for nested emphasis). */
export function parseInline(input: string): InlineNode[] {
  const nodes: InlineNode[] = []
  let buffer = ''
  let index = 0

  const flush = () => {
    if (buffer !== '') {
      nodes.push({ type: 'text', text: buffer })
      buffer = ''
    }
  }

  while (index < input.length) {
    const character = input[index]

    if (character === '`') {
      const end = input.indexOf('`', index + 1)
      if (end > index + 1) {
        flush()
        nodes.push({ type: 'code', text: input.slice(index + 1, end) })
        index = end + 1
        continue
      }
      buffer += character
      index += 1
      continue
    }

    if (character === '*' && input.startsWith('**', index)) {
      const end = findClosing(input, '**', index + 2)
      if (end !== -1) {
        flush()
        nodes.push({ type: 'bold', children: parseInline(input.slice(index + 2, end)) })
        index = end + 2
        continue
      }
      // Unbalanced: the two stars stay literal text.
      buffer += '**'
      index += 2
      continue
    }

    if (character === '*' || character === '_') {
      const opens =
        character === '*' || !isWordCharacter(input[index - 1])
      const end = opens ? findClosing(input, character, index + 1) : -1
      if (end !== -1) {
        flush()
        nodes.push({ type: 'italic', children: parseInline(input.slice(index + 1, end)) })
        index = end + 1
        continue
      }
      buffer += character
      index += 1
      continue
    }

    buffer += character
    index += 1
  }

  flush()
  return nodes
}

/**
 * Parses a whole assistant answer into blocks. Blank lines separate paragraphs, a line that
 * starts with `- ` / `* ` or `1. ` opens a list, and every other line is a paragraph line (the
 * line breaks inside a paragraph are kept as `break` nodes).
 */
export function formatChat(text: string): ChatBlock[] {
  const lines = text.replace(/\r\n?/g, '\n').split('\n')
  const blocks: ChatBlock[] = []

  let paragraph: InlineNode[] = []
  let list: { ordered: boolean; start: number; items: InlineNode[][] } | null = null

  const flushParagraph = () => {
    if (paragraph.length > 0) {
      blocks.push({ type: 'paragraph', content: paragraph })
      paragraph = []
    }
  }

  const flushList = () => {
    if (list !== null) {
      blocks.push({ type: 'list', ...list })
      list = null
    }
  }

  for (const line of lines) {
    const bullet = BULLET_LINE.exec(line)
    const numbered = NUMBERED_LINE.exec(line)

    if (bullet) {
      flushParagraph()
      if (list === null || list.ordered) {
        flushList()
        list = { ordered: false, start: 1, items: [] }
      }
      list.items.push(parseInline(bullet[1]))
      continue
    }

    if (numbered) {
      flushParagraph()
      const start = Number(numbered[1])
      if (list === null || !list.ordered) {
        flushList()
        list = { ordered: true, start, items: [] }
      }
      list.items.push(parseInline(numbered[2]))
      continue
    }

    flushList()

    if (line.trim() === '') {
      flushParagraph()
      continue
    }

    if (paragraph.length > 0) {
      paragraph.push({ type: 'break' })
    }
    paragraph.push(...parseInline(line.trimEnd()))
  }

  flushList()
  flushParagraph()
  return blocks
}

/** The plain text of a node, for tests and for an accessible label. */
export function inlineText(nodes: readonly InlineNode[]): string {
  return nodes
    .map((node) => {
      switch (node.type) {
        case 'text':
          return node.text
        case 'code':
          return node.text
        case 'break':
          return '\n'
        default:
          return inlineText(node.children)
      }
    })
    .join('')
}
