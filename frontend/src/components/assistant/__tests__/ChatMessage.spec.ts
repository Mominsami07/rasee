import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import ChatMessage from '../ChatMessage.vue'
import { formatChat, inlineText, parseInline } from '../../../assistant/formatChat'
import type { MessageResponse } from '../../../services/assistantApi'

function makeMessage(overrides: Partial<MessageResponse> = {}): MessageResponse {
  return {
    id: '44444444-4444-4444-4444-444444444444',
    sequence: 1,
    role: 'assistant',
    content: 'Hello',
    toolCalls: null,
    toolCallId: null,
    createdAtUtc: '2026-12-08T10:00:00Z',
    ...overrides,
  }
}

function mountMessage(message: MessageResponse) {
  return mount(ChatMessage, { props: { message } })
}

/** Every tag of an element, so a hostile sample can be checked for nothing but text. */
function tagsOf(html: string): string[] {
  return [...html.matchAll(/<([a-z][a-z0-9]*)\b/gi)].map((match) => match[1].toLowerCase())
}

describe('formatChat', () => {
  it('turns **bold** into a bold node', () => {
    const blocks = formatChat('This is **important** text')
    expect(blocks).toHaveLength(1)
    expect(blocks[0]).toMatchObject({ type: 'paragraph' })
    const content = blocks[0].type === 'paragraph' ? blocks[0].content : []
    expect(content.map((node) => node.type)).toEqual(['text', 'bold', 'text'])
    expect(content[1]).toEqual({ type: 'bold', children: [{ type: 'text', text: 'important' }] })
  })

  it('turns *italic* and _italic_ into italic nodes', () => {
    expect(parseInline('*one*')).toEqual([{ type: 'italic', children: [{ type: 'text', text: 'one' }] }])
    expect(parseInline('_two_')).toEqual([{ type: 'italic', children: [{ type: 'text', text: 'two' }] }])
  })

  it('keeps snake_case words literal', () => {
    expect(parseInline('call set_task_status now')).toEqual([
      { type: 'text', text: 'call set_task_status now' },
    ])
  })

  it('turns - and * lines into a bulleted list', () => {
    const blocks = formatChat('- first\n- second\n* third')
    expect(blocks).toHaveLength(1)
    expect(blocks[0]).toMatchObject({ type: 'list', ordered: false })
    const items = blocks[0].type === 'list' ? blocks[0].items.map(inlineText) : []
    expect(items).toEqual(['first', 'second', 'third'])
  })

  it('turns 1. lines into a numbered list that keeps its start', () => {
    const blocks = formatChat('Intro\n\n3. three\n4. four')
    expect(blocks[1]).toMatchObject({ type: 'list', ordered: true, start: 3 })
    const items = blocks[1].type === 'list' ? blocks[1].items.map(inlineText) : []
    expect(items).toEqual(['three', 'four'])
  })

  it('parses inline code', () => {
    expect(parseInline('run `npm test` now')).toEqual([
      { type: 'text', text: 'run ' },
      { type: 'code', text: 'npm test' },
      { type: 'text', text: ' now' },
    ])
  })

  it('keeps line breaks inside a paragraph and blank lines as paragraph splits', () => {
    const blocks = formatChat('Line one\nLine two\n\nSecond paragraph')
    expect(blocks).toHaveLength(2)
    const first = blocks[0].type === 'paragraph' ? blocks[0].content : []
    expect(first.map((node) => node.type)).toEqual(['text', 'break', 'text'])
    expect(blocks[1]).toMatchObject({ type: 'paragraph' })
  })

  it('leaves an unbalanced ** literal', () => {
    expect(parseInline('a **b')).toEqual([{ type: 'text', text: 'a **b' }])
    expect(inlineText(parseInline('** not bold'))).toBe('** not bold')
  })

  it('keeps hostile HTML as literal text', () => {
    const blocks = formatChat('<img src=x onerror=alert(1)> and <script>alert(1)</script>')
    const text = blocks
      .map((block) => (block.type === 'paragraph' ? inlineText(block.content) : ''))
      .join('\n')
    expect(text).toBe('<img src=x onerror=alert(1)> and <script>alert(1)</script>')
  })
})

describe('ChatMessage', () => {
  it('renders bold, italic, code, a list and line breaks for an assistant message', () => {
    const wrapper = mountMessage(
      makeMessage({
        content:
          'Plan for today\n**Focus** on _one_ thing, `code` included.\n- first item\n- second item\n1. step one',
      }),
    )

    expect(wrapper.find('strong').text()).toBe('Focus')
    expect(wrapper.find('em').text()).toBe('one')
    expect(wrapper.find('code').text()).toBe('code')
    expect(wrapper.findAll('ul li').map((item) => item.text())).toEqual(['first item', 'second item'])
    expect(wrapper.findAll('ol li').map((item) => item.text())).toEqual(['step one'])
    expect(wrapper.findAll('br')).toHaveLength(1)
  })

  it('shows an unbalanced ** literally', () => {
    const wrapper = mountMessage(makeMessage({ content: 'a **b' }))

    expect(wrapper.find('strong').exists()).toBe(false)
    expect(wrapper.find('[data-testid="chat-message-text"]').text()).toBe('a **b')
  })

  it('renders <img> and <script> inside bold as text, with no img or script element', () => {
    const wrapper = mountMessage(
      makeMessage({ content: '**<img src=x onerror=alert(1)> <script>alert(1)</script>**' }),
    )

    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
    expect(wrapper.find('strong').text()).toBe(
      '<img src=x onerror=alert(1)> <script>alert(1)</script>',
    )
    expect(tagsOf(wrapper.html()).filter((tag) => tag === 'img' || tag === 'script')).toEqual([])
  })

  it('renders hostile input inside a list item as text', () => {
    const wrapper = mountMessage(
      makeMessage({ content: '- <img src=x onerror=alert(1)>\n- <script>alert(1)</script>' }),
    )

    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
    expect(wrapper.findAll('ul li').map((item) => item.text())).toEqual([
      '<img src=x onerror=alert(1)>',
      '<script>alert(1)</script>',
    ])
  })

  it('does not format a user message: it stays exactly as typed', () => {
    const content = '**not bold** and - not a list\nsecond line `not code`'
    const wrapper = mountMessage(makeMessage({ role: 'user', content }))

    expect(wrapper.find('strong').exists()).toBe(false)
    expect(wrapper.find('em').exists()).toBe(false)
    expect(wrapper.find('code').exists()).toBe(false)
    expect(wrapper.find('ul').exists()).toBe(false)
    expect(wrapper.find('[data-testid="chat-message-text"]').text()).toBe(content)
  })

  it('keeps the role test id and the screen-reader prefix', () => {
    const wrapper = mountMessage(makeMessage({ role: 'user', content: 'Hi' }))

    expect(wrapper.attributes('data-testid')).toBe('chat-message-user')
    expect(wrapper.find('.sr-only').text()).toBe('You said:')
  })

  // --- R-05: the bubbles ----------------------------------------------------
  it('puts the user bubble on the right, inverse, at most 70% wide', () => {
    const wrapper = mountMessage(makeMessage({ role: 'user', content: 'Hi' }))
    const bubble = wrapper.find('[data-testid="chat-message-text"]').element.parentElement!

    expect(wrapper.classes()).toContain('justify-end')
    expect(bubble.className).toContain('bg-inverse')
    expect(bubble.className).toContain('text-on-inverse')
    expect(bubble.className).toContain('max-w-[70%]')
    expect(wrapper.find('[data-testid="assistant-avatar"]').exists()).toBe(false)
  })

  it('puts the assistant bubble on the left, tinted, with an avatar dot', () => {
    const wrapper = mountMessage(makeMessage({ content: 'Hello' }))
    const bubble = wrapper.find('[data-testid="chat-message-text"]').element.parentElement!

    expect(wrapper.classes()).toContain('justify-start')
    expect(bubble.className).toContain('bg-surface-2')
    expect(wrapper.find('[data-testid="assistant-avatar"]').exists()).toBe(true)
  })

  it('renders hostile text literally in both bubbles', () => {
    const hostile = '<img src=x onerror=alert(1)><script>alert(2)</script>'
    for (const role of ['user', 'assistant'] as const) {
      const wrapper = mountMessage(makeMessage({ role, content: hostile }))

      expect(wrapper.find('img').exists()).toBe(false)
      expect(wrapper.find('script').exists()).toBe(false)
      expect(wrapper.find('[data-testid="chat-message-text"]').text()).toBe(hostile)
    }
  })

  it('renders the formatChat output of an assistant answer (bold, list) as plain elements', () => {
    const wrapper = mountMessage(makeMessage({ content: '**Focus**\n- one' }))

    expect(wrapper.find('strong').text()).toBe('Focus')
    expect(wrapper.findAll('ul li').map((item) => item.text())).toEqual(['one'])
  })
})
