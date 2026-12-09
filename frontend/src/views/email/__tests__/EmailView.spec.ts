import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import EmailView from '../EmailView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  listMessages,
  type GmailListItem,
  type GmailListResponse,
} from '../../../services/gmailApi'
import { getStatus, type GoogleStatus } from '../../../services/googleApi'

vi.mock('../../../services/gmailApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/gmailApi')>()
  return { ...actual, listMessages: vi.fn() }
})

vi.mock('../../../services/googleApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/googleApi')>()
  return { ...actual, getStatus: vi.fn() }
})

function makeItem(overrides: Partial<GmailListItem> = {}): GmailListItem {
  return {
    id: 'msg1',
    threadId: 'thr1',
    from: { name: 'Ada Example', address: 'ada@example.com' },
    subject: 'Quarterly numbers',
    date: '2026-12-08T09:00:00Z',
    snippet: 'Here are the numbers',
    labels: ['INBOX'],
    unread: false,
    importance: { level: 'normal', reasons: [] },
    ...overrides,
  }
}

function page(overrides: Partial<GmailListResponse> = {}): GmailListResponse {
  return { mode: 'fake', items: [makeItem()], nextPageToken: null, ...overrides }
}

const connected: GoogleStatus = {
  mode: 'live',
  connected: true,
  status: 'connected',
  accountEmail: 'owner@example.com',
  scopes: [],
  reconnectReason: null,
  features: { gmail: true, calendar: true },
}

async function mountAt(path = '/email') {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(EmailView, { global: { plugins: [router, createPinia()] } })
  await flushPromises()
  return { wrapper, router }
}

describe('EmailView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(getStatus).mockResolvedValue(connected)
    vi.mocked(listMessages).mockResolvedValue(page())
  })

  it('renders the list items with sender, subject, snippet, date, unread and importance', async () => {
    vi.mocked(listMessages).mockResolvedValue(
      page({
        items: [
          makeItem({
            id: 'msg1',
            unread: true,
            importance: { level: 'high', reasons: ['starred'] },
          }),
        ],
      }),
    )
    const { wrapper } = await mountAt()

    const item = wrapper.find('[data-testid="email-item-msg1"]')
    expect(item.find('[data-testid="email-sender"]').text()).toBe('Ada Example')
    expect(item.find('[data-testid="email-subject"]').text()).toBe('Quarterly numbers')
    expect(item.find('[data-testid="email-snippet"]').text()).toBe('Here are the numbers')
    expect(item.find('[data-testid="email-date"]').text()).not.toBe('')
    expect(item.find('[data-testid="unread-mark"]').exists()).toBe(true)
    expect(item.find('[data-testid="importance-badge"]').text()).toBe('Important')
    expect(item.find('a').attributes('href')).toBe('/email/msg1')
  })

  // Mandatory 1a: one pill test per importance tone used (high warning, normal neutral, low muted).
  it.each([
    ['high', 'Important', 'warning'],
    ['normal', 'Normal', 'neutral'],
    ['low', 'Low priority', 'muted'],
  ] as const)('shows a %s importance as a pill with the %s tone', async (level, text, tone) => {
    vi.mocked(listMessages).mockResolvedValue(
      page({ items: [makeItem({ importance: { level, reasons: [] } })] }),
    )
    const { wrapper } = await mountAt()

    const badge = wrapper.find('[data-testid="importance-badge"]')
    expect(badge.text()).toBe(text)
    expect(badge.attributes('data-tone')).toBe(tone)
  })

  // Mandatory 1b: the skeleton rows while the first page loads.
  it('shows skeleton rows while the list loads', async () => {
    vi.mocked(listMessages).mockImplementation(() => new Promise(() => {}))
    const { wrapper } = await mountAt()

    const skeleton = wrapper.find('[data-testid="email-loading"]')
    expect(skeleton.exists()).toBe(true)
    expect(wrapper.findAll('[data-testid="email-skeleton-row"]').length).toBeGreaterThan(0)
    expect(wrapper.find('[data-testid="email-item-msg1"]').exists()).toBe(false)
  })

  it('falls back to the address when the sender has no name', async () => {
    vi.mocked(listMessages).mockResolvedValue(
      page({ items: [makeItem({ from: { name: '  ', address: 'plain@example.com' } })] }),
    )
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="email-sender"]').text()).toBe('plain@example.com')
  })

  it('shows the demo banner in fake mode', async () => {
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="fake-banner"]').text()).toBe('Demo mailbox: synthetic messages')
  })

  it('does not show the demo banner in live mode', async () => {
    vi.mocked(listMessages).mockResolvedValue(page({ mode: 'live' }))
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="fake-banner"]').exists()).toBe(false)
  })

  it('searches with the typed text', async () => {
    const { wrapper } = await mountAt()

    await wrapper.find('[data-testid="search-input"] input').setValue('from:ada')
    await wrapper.find('[data-testid="search-input"] input').trigger('change')
    await flushPromises()

    expect(listMessages).toHaveBeenLastCalledWith({ q: 'from:ada', label: 'INBOX' })
  })

  it('switches the label to Sent', async () => {
    const { wrapper } = await mountAt()

    await wrapper.find('[data-testid="label-SENT"]').trigger('click')
    await flushPromises()

    expect(listMessages).toHaveBeenLastCalledWith({ q: '', label: 'SENT' })
    expect(wrapper.find('[data-testid="label-SENT"]').attributes('aria-pressed')).toBe('true')
  })

  it('loads the next page and appends it', async () => {
    vi.mocked(listMessages).mockResolvedValueOnce(page({ nextPageToken: 'page-two-token' }))
    const { wrapper } = await mountAt()
    expect(wrapper.findAll('[data-testid^="email-item-"]')).toHaveLength(1)

    vi.mocked(listMessages).mockResolvedValueOnce(
      page({ items: [makeItem({ id: 'msg2', subject: 'Second page' })], nextPageToken: null }),
    )
    await wrapper.find('[data-testid="load-more"]').trigger('click')
    await flushPromises()

    expect(listMessages).toHaveBeenLastCalledWith({ q: '', label: 'INBOX', pageToken: 'page-two-token' })
    expect(wrapper.findAll('[data-testid^="email-item-"]')).toHaveLength(2)
    expect(wrapper.find('[data-testid="load-more"]').exists()).toBe(false)
  })

  it('hides Load more when there is no next page', async () => {
    const { wrapper } = await mountAt()
    expect(wrapper.find('[data-testid="load-more"]').exists()).toBe(false)
  })

  it('shows the empty state', async () => {
    vi.mocked(listMessages).mockResolvedValue(page({ items: [] }))
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="email-empty"]').exists()).toBe(true)
  })

  it('shows a list error with a retry', async () => {
    vi.mocked(listMessages).mockRejectedValueOnce(new ApiError('Gmail is unavailable.', { status: 503 }))
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="email-error"]').text()).toContain('Gmail is unavailable.')

    await wrapper.find('[data-testid="email-retry"]').trigger('click')
    await flushPromises()
    expect(wrapper.findAll('[data-testid^="email-item-"]')).toHaveLength(1)
  })

  it('invites to connect Google when live and not connected', async () => {
    vi.mocked(getStatus).mockResolvedValue({
      ...connected,
      connected: false,
      status: 'notConnected',
    })
    vi.mocked(listMessages).mockResolvedValue(page({ mode: 'live' }))
    const { wrapper } = await mountAt()

    const cta = wrapper.find('[data-testid="connect-cta"]')
    expect(cta.text()).toContain('Google is not connected.')
    expect(cta.find('a').attributes('href')).toBe('/settings/google')
  })

  it('explains a required reconnect', async () => {
    vi.mocked(getStatus).mockResolvedValue({
      ...connected,
      connected: false,
      status: 'reconnectNeeded',
      reconnectReason: 'The authorization expired.',
    })
    vi.mocked(listMessages).mockResolvedValue(page({ mode: 'live' }))
    const { wrapper } = await mountAt()

    const cta = wrapper.find('[data-testid="connect-cta"]')
    expect(cta.text()).toContain('The authorization expired.')
    expect(cta.text()).toContain('Connect Google')
  })

  it('keeps an email subject as text, never as markup', async () => {
    vi.mocked(listMessages).mockResolvedValue(
      page({ items: [makeItem({ subject: '<img src=x onerror=alert(1)>' })] }),
    )
    const { wrapper } = await mountAt()

    const subject = wrapper.find('[data-testid="email-subject"]')
    expect(subject.text()).toBe('<img src=x onerror=alert(1)>')
    expect(subject.find('img').exists()).toBe(false)
  })

  // Mandatory 2 (list half): a hostile subject, sender and snippet stay literal text.
  it('renders a hostile subject, sender and snippet literally', async () => {
    const hostile = '<img src=x onerror=alert(1)>'
    vi.mocked(listMessages).mockResolvedValue(
      page({
        items: [
          makeItem({
            from: { name: `<script>alert(2)</script>`, address: 'x@example.com' },
            subject: hostile,
            snippet: '<b>bold?</b> https://example.com/x',
          }),
        ],
      }),
    )
    const { wrapper } = await mountAt()

    const item = wrapper.find('[data-testid="email-item-msg1"]')
    expect(item.find('[data-testid="email-sender"]').text()).toBe('<script>alert(2)</script>')
    expect(item.find('[data-testid="email-subject"]').text()).toBe(hostile)
    expect(item.find('[data-testid="email-snippet"]').text()).toBe('<b>bold?</b> https://example.com/x')

    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
    expect(wrapper.find('b').exists()).toBe(false)
    expect(item.findAll('a').map((link) => link.attributes('href'))).toEqual(['/email/msg1'])
  })

  // Mandatory 5: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const { wrapper } = await mountAt()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="email-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="email-item-msg1"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
