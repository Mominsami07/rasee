import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import EmailDetailView from '../EmailDetailView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  acceptActionItem,
  getMessage,
  getMessageSummary,
  getThread,
  getThreadSummary,
  proposeActionItems,
  suggestReplyDraft,
  summarizeMessage,
  summarizeThread,
  type EmailDraftResponse,
  type EmailSummaryResponse,
  type GmailMessageDetail,
} from '../../../services/gmailApi'
import type { Task } from '../../../services/tasksApi'

vi.mock('../../../services/gmailApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/gmailApi')>()
  return {
    ...actual,
    getMessage: vi.fn(),
    getThread: vi.fn(),
    summarizeMessage: vi.fn(),
    getMessageSummary: vi.fn(),
    summarizeThread: vi.fn(),
    getThreadSummary: vi.fn(),
    proposeActionItems: vi.fn(),
    acceptActionItem: vi.fn(),
    suggestReplyDraft: vi.fn(),
    getDraft: vi.fn(),
    updateDraft: vi.fn(),
    approveDraft: vi.fn(),
    rejectDraft: vi.fn(),
  }
})

function makeMessage(overrides: Partial<GmailMessageDetail> = {}): GmailMessageDetail {
  return {
    id: 'msg1',
    threadId: 'thr1',
    from: { name: 'Ada Example', address: 'ada@example.com' },
    to: [{ name: '', address: 'owner@example.com' }],
    cc: [],
    subject: 'Quarterly numbers',
    date: '2026-12-08T09:00:00Z',
    snippet: 'Here are the numbers',
    labels: ['INBOX'],
    unread: false,
    importance: { level: 'normal', reasons: [] },
    bodyText: 'Hello,\nHere are the numbers.',
    bodySource: 'plain',
    bodyTruncated: false,
    attachments: [],
    messageIdHeader: null,
    ...overrides,
  }
}

function makeSummary(overrides: Partial<EmailSummaryResponse> = {}): EmailSummaryResponse {
  return {
    summary: 'The sender shares the quarterly numbers.',
    model: 'subq-savant-1.4',
    createdAt: '2026-12-08T10:00:00Z',
    mode: 'fake',
    ...overrides,
  }
}

const task: Task = {
  id: '22222222-2222-2222-2222-222222222222',
  title: 'Review the numbers',
  description: null,
  status: 'todo',
  priority: 'medium',
  dueDate: null,
  categoryId: null,
  categoryName: null,
  createdAtUtc: '',
  updatedAtUtc: '',
  completedAtUtc: null,
  isOverdue: false,
}

async function mountAt(path = '/email/msg1') {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(EmailDetailView, { global: { plugins: [router, createPinia()] } })
  await flushPromises()
  return { wrapper, router }
}

describe('EmailDetailView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(getMessage).mockResolvedValue({ mode: 'fake', item: makeMessage() })
    vi.mocked(getThread).mockResolvedValue({
      mode: 'fake',
      item: {
        id: 'thr1',
        messages: [
          makeMessage({ id: 'older', bodyText: 'First message', date: '2026-12-01T09:00:00Z' }),
          makeMessage({ id: 'msg1', bodyText: 'Second message', date: '2026-12-08T09:00:00Z' }),
        ],
      },
    })
    vi.mocked(getMessageSummary).mockResolvedValue(null)
    vi.mocked(getThreadSummary).mockResolvedValue(null)
  })

  it('loads the message of the route (deep link) and its thread', async () => {
    const { wrapper } = await mountAt()

    expect(getMessage).toHaveBeenCalledWith('msg1')
    expect(getThread).toHaveBeenCalledWith('thr1')
    expect(wrapper.find('[data-testid="message-subject"]').text()).toBe('Quarterly numbers')
    expect(wrapper.find('[data-testid="message-from"]').text()).toBe('Ada Example <ada@example.com>')
  })

  it('renders the body as text with its line breaks, and the thread oldest first', async () => {
    const { wrapper } = await mountAt()

    const body = wrapper.find('[data-testid="message-body"]')
    expect(body.text()).toContain('Hello,')
    expect(body.classes()).toContain('whitespace-pre-wrap')

    const threadItems = wrapper.findAll('[data-testid^="thread-message-"]')
    expect(threadItems.map((item) => item.attributes('data-testid'))).toEqual([
      'thread-message-older',
      'thread-message-msg1',
    ])
  })

  it('shows a load error with a retry', async () => {
    vi.mocked(getMessage).mockRejectedValueOnce(new ApiError('Message not found.', { status: 404 }))
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="message-error"]').text()).toContain('Message not found.')

    await wrapper.find('[data-testid="message-error"] button').trigger('click')
    await flushPromises()
    expect(wrapper.find('[data-testid="message-detail"]').exists()).toBe(true)
  })

  it('keeps a thread error separate from the message', async () => {
    vi.mocked(getThread).mockRejectedValueOnce(new ApiError('Thread is unavailable.', { status: 503 }))
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="message-detail"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="thread-error"]').text()).toContain('Thread is unavailable.')
  })

  it('shows the stored summary when the GET returns one, with its model and date', async () => {
    vi.mocked(getMessageSummary).mockResolvedValue(makeSummary())

    const { wrapper } = await mountAt()

    const summary = wrapper.find('[data-testid="summary-message"]')
    expect(summary.find('[data-testid="summary-text-message"]').text()).toContain('quarterly numbers')
    expect(summary.find('[data-testid="summary-meta-message"]').text()).toContain('subq-savant-1.4')
    expect(summary.find('[data-testid="summary-meta-message"]').text()).not.toBe('Model: subq-savant-1.4 · ')
  })

  it('summarizes only on a click and shows the loading state', async () => {
    let resolveSummary: (value: EmailSummaryResponse) => void = () => {}
    vi.mocked(summarizeMessage).mockImplementation(
      () => new Promise((resolve) => (resolveSummary = resolve)),
    )
    const { wrapper } = await mountAt()

    expect(summarizeMessage).not.toHaveBeenCalled()
    await wrapper.find('[data-testid="summarize-message"]').trigger('click')

    expect(wrapper.find('[data-testid="summary-loading-message"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="summarize-message"]').attributes('disabled')).toBeDefined()

    resolveSummary(makeSummary({ summary: 'A fresh summary.' }))
    await flushPromises()

    expect(summarizeMessage).toHaveBeenCalledWith('msg1')
    expect(wrapper.find('[data-testid="summary-text-message"]').text()).toBe('A fresh summary.')
  })

  it('summarizes the thread with its own button', async () => {
    vi.mocked(summarizeThread).mockResolvedValue(makeSummary({ summary: 'A thread summary.' }))
    const { wrapper } = await mountAt()

    await wrapper.find('[data-testid="summarize-thread"]').trigger('click')
    await flushPromises()

    expect(summarizeThread).toHaveBeenCalledWith('thr1')
    expect(wrapper.find('[data-testid="summary-text-thread"]').text()).toBe('A thread summary.')
  })

  it('shows the action-item cards and accepts one exactly once', async () => {
    vi.mocked(proposeActionItems).mockResolvedValue({
      mode: 'fake',
      items: [{ title: 'Review the numbers', dueDate: '2026-12-10', notes: 'From Ada' }],
    })
    vi.mocked(acceptActionItem).mockResolvedValue(task)
    const { wrapper } = await mountAt()

    expect(proposeActionItems).not.toHaveBeenCalled()
    await wrapper.find('[data-testid="find-action-items"]').trigger('click')
    await flushPromises()

    expect(proposeActionItems).toHaveBeenCalledWith('msg1')
    expect((wrapper.find('[data-testid="action-item-title-0"]').element as HTMLInputElement).value).toBe(
      'Review the numbers',
    )

    await wrapper.find('[data-testid="action-item-accept-0"]').trigger('click')
    await flushPromises()

    expect(acceptActionItem).toHaveBeenCalledTimes(1)
    expect(acceptActionItem).toHaveBeenCalledWith({
      title: 'Review the numbers',
      dueDate: '2026-12-10',
      notes: 'From Ada',
      sourceMessageId: 'msg1',
    })
    const card = wrapper.find('[data-testid="action-item-0"]')
    expect(card.find('[data-testid="action-item-done"]').text()).toBe('Task created')
    expect(card.find('[data-testid="action-item-task-link"]').attributes('href')).toBe('/tasks')
    expect(card.find('[data-testid="action-item-accept-0"]').exists()).toBe(false)

    // Nothing is accepted twice.
    await card.trigger('click')
    expect(acceptActionItem).toHaveBeenCalledTimes(1)
  })

  it('sends the edited values of a card', async () => {
    vi.mocked(proposeActionItems).mockResolvedValue({
      mode: 'fake',
      items: [{ title: 'Old title', dueDate: null, notes: null }],
    })
    vi.mocked(acceptActionItem).mockResolvedValue(task)
    const { wrapper } = await mountAt()
    await wrapper.find('[data-testid="find-action-items"]').trigger('click')
    await flushPromises()

    await wrapper.find('[data-testid="action-item-title-0"]').setValue('New title')
    await wrapper.find('[data-testid="action-item-due-0"]').setValue('2026-12-20')
    await wrapper.find('[data-testid="action-item-accept-0"]').trigger('click')
    await flushPromises()

    expect(acceptActionItem).toHaveBeenCalledWith({
      title: 'New title',
      dueDate: '2026-12-20',
      notes: null,
      sourceMessageId: 'msg1',
    })
  })

  it('shows every field error of a 400 at once', async () => {
    vi.mocked(proposeActionItems).mockResolvedValue({
      mode: 'fake',
      items: [{ title: '', dueDate: 'not-a-date', notes: null }],
    })
    vi.mocked(acceptActionItem).mockRejectedValue(
      new ApiError('validation', {
        status: 400,
        errors: {
          title: ['Title is required.'],
          dueDate: ['Due date must be a valid date.'],
          sourceMessageId: ['Source message id is required.'],
        },
      }),
    )
    const { wrapper } = await mountAt()
    await wrapper.find('[data-testid="find-action-items"]').trigger('click')
    await flushPromises()

    await wrapper.find('[data-testid="action-item-accept-0"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="action-item-error-title-0"]').text()).toBe('Title is required.')
    expect(wrapper.find('[data-testid="action-item-error-dueDate-0"]').text()).toContain('valid date')
    expect(wrapper.find('[data-testid="action-item-error-sourceMessageId"]').text()).toBe(
      'Source message id is required.',
    )
    // The card is still proposed: no task was created.
    expect(wrapper.find('[data-testid="action-item-done"]').exists()).toBe(false)
  })

  it('shows the 502 message and no cards when the AI answer is unreadable', async () => {
    vi.mocked(proposeActionItems).mockRejectedValue(
      new ApiError('The AI answer could not be read', { status: 502 }),
    )
    const { wrapper } = await mountAt()

    await wrapper.find('[data-testid="find-action-items"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="action-items-error"]').text()).toContain(
      'The AI answer could not be read',
    )
    expect(wrapper.find('[data-testid="action-item-0"]').exists()).toBe(false)
  })

  it('creates a reply draft on a click and opens the editor', async () => {
    const draft: EmailDraftResponse = {
      id: '11111111-1111-1111-1111-111111111111',
      threadId: 'thr1',
      inReplyToMessageId: 'msg1',
      to: 'ada@example.com',
      subject: 'Re: Quarterly numbers',
      body: 'Thanks for the numbers.',
      status: 'proposed',
      createdAt: '2026-12-08T10:00:00Z',
    }
    vi.mocked(suggestReplyDraft).mockResolvedValue(draft)
    const { wrapper } = await mountAt()

    expect(suggestReplyDraft).not.toHaveBeenCalled()
    await wrapper.find('[data-testid="draft-reply"]').trigger('click')
    await flushPromises()

    expect(suggestReplyDraft).toHaveBeenCalledWith('msg1')
    expect(wrapper.find('[data-testid="draft-editor"]').exists()).toBe(true)
    expect((wrapper.find('[data-testid="draft-body"]').element as HTMLTextAreaElement).value).toBe(
      'Thanks for the numbers.',
    )
  })

  it('renders a hostile subject and body literally: no img, no script, no link', async () => {
    const hostile = '<img src=x onerror=alert(1)> <script>alert(2)</script> https://example.com/x'
    vi.mocked(getMessage).mockResolvedValue({
      mode: 'fake',
      item: makeMessage({ subject: hostile, bodyText: hostile }),
    })
    vi.mocked(getThread).mockResolvedValue({
      mode: 'fake',
      item: { id: 'thr1', messages: [makeMessage({ id: 'msg1', bodyText: hostile })] },
    })

    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="message-subject"]').text()).toBe(hostile)
    expect(wrapper.find('[data-testid="message-body"]').text()).toContain('<script>')
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
    // A URL in email text stays text.
    expect(wrapper.find('[data-testid="message-body"] a').exists()).toBe(false)
    expect(wrapper.findAll('a[href="https://example.com/x"]')).toHaveLength(0)
  })

  // Mandatory 2 (detail half): a hostile sender and snippet stay literal too.
  it('renders a hostile sender and snippet literally in the detail and the thread', async () => {
    const hostile = '<img src=x onerror=alert(1)>'
    vi.mocked(getMessage).mockResolvedValue({
      mode: 'fake',
      item: makeMessage({ from: { name: hostile, address: 'x@example.com' }, snippet: hostile }),
    })
    vi.mocked(getThread).mockResolvedValue({
      mode: 'fake',
      item: { id: 'thr1', messages: [makeMessage({ id: 'msg1', from: { name: hostile, address: 'x@example.com' } })] },
    })

    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="message-from"]').text()).toBe(`${hostile} <x@example.com>`)
    expect(wrapper.find('[data-testid="thread-message-msg1"]').text()).toContain(hostile)
    expect(wrapper.find('img').exists()).toBe(false)
  })

  // Mandatory 3a: the pill buttons still call the same API functions with the same ids.
  it('keeps every AI action button wired to its API function', async () => {
    vi.mocked(summarizeMessage).mockResolvedValue(makeSummary())
    vi.mocked(summarizeThread).mockResolvedValue(makeSummary())
    vi.mocked(proposeActionItems).mockResolvedValue({ mode: 'fake', items: [] })
    vi.mocked(suggestReplyDraft).mockResolvedValue({
      id: 'draft-1',
      threadId: 'thr1',
      inReplyToMessageId: 'msg1',
      to: 'ada@example.com',
      subject: 'Re: Quarterly numbers',
      body: 'Thanks!',
      status: 'proposed',
      createdAt: '2026-12-08T10:00:00Z',
    })
    const { wrapper } = await mountAt()

    await wrapper.find('[data-testid="summarize-message"]').trigger('click')
    await flushPromises()
    await wrapper.find('[data-testid="summarize-thread"]').trigger('click')
    await flushPromises()
    await wrapper.find('[data-testid="find-action-items"]').trigger('click')
    await flushPromises()
    await wrapper.find('[data-testid="draft-reply"]').trigger('click')
    await flushPromises()

    expect(summarizeMessage).toHaveBeenCalledWith('msg1')
    expect(summarizeThread).toHaveBeenCalledWith('thr1')
    expect(proposeActionItems).toHaveBeenCalledWith('msg1')
    expect(suggestReplyDraft).toHaveBeenCalledWith('msg1')
  })

  // Mandatory 3b: an AI result renders in the tinted (info-soft) card, as text.
  it('renders an AI result in the tinted card as text', async () => {
    const hostile = '<img src=x onerror=alert(1)> <script>alert(2)</script>'
    vi.mocked(summarizeMessage).mockResolvedValue(makeSummary({ summary: hostile }))
    const { wrapper } = await mountAt()

    await wrapper.find('[data-testid="summarize-message"]').trigger('click')
    await flushPromises()

    const card = wrapper.find('[data-testid="summary-message"]')
    expect(card.classes()).toContain('bg-info-soft')
    expect(card.find('[data-testid="summary-text-message"]').text()).toBe(hostile)
    expect(card.find('img').exists()).toBe(false)
    expect(card.find('script').exists()).toBe(false)
  })

  // Mandatory 5: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const { wrapper } = await mountAt()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="email-detail-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="message-detail"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
