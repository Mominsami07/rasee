import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useEmailStore } from '../email'
import { ApiError } from '../../services/http'
import {
  acceptActionItem,
  approveDraft,
  getDraft,
  getMessage,
  getMessageSummary,
  getThread,
  getThreadSummary,
  listDrafts,
  listMessages,
  proposeActionItems,
  rejectDraft,
  suggestReplyDraft,
  summarizeMessage,
  summarizeThread,
  updateDraft,
  type EmailDraftResponse,
  type EmailSummaryResponse,
  type GmailListItem,
  type GmailMessageDetail,
} from '../../services/gmailApi'
import { disconnect, getStatus, startConnect, type GoogleStatus } from '../../services/googleApi'

vi.mock('../../services/gmailApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../services/gmailApi')>()
  return {
    ...actual,
    listMessages: vi.fn(),
    getMessage: vi.fn(),
    getThread: vi.fn(),
    summarizeMessage: vi.fn(),
    getMessageSummary: vi.fn(),
    summarizeThread: vi.fn(),
    getThreadSummary: vi.fn(),
    proposeActionItems: vi.fn(),
    acceptActionItem: vi.fn(),
    suggestReplyDraft: vi.fn(),
    listDrafts: vi.fn(),
    getDraft: vi.fn(),
    updateDraft: vi.fn(),
    approveDraft: vi.fn(),
    rejectDraft: vi.fn(),
  }
})

vi.mock('../../services/googleApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../services/googleApi')>()
  return {
    ...actual,
    getStatus: vi.fn(),
    startConnect: vi.fn(),
    disconnect: vi.fn(),
  }
})

const googleStatus: GoogleStatus = {
  mode: 'live',
  connected: true,
  status: 'connected',
  accountEmail: 'owner@example.com',
  scopes: ['https://www.googleapis.com/auth/gmail.readonly'],
  reconnectReason: null,
  features: { gmail: true, calendar: true },
}

function makeListItem(overrides: Partial<GmailListItem> = {}): GmailListItem {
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

function makeDraft(overrides: Partial<EmailDraftResponse> = {}): EmailDraftResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    threadId: 'thr1',
    inReplyToMessageId: 'msg1',
    to: 'ada@example.com',
    subject: 'Re: Quarterly numbers',
    body: 'Thanks!',
    status: 'proposed',
    createdAt: '2026-12-08T10:00:00Z',
    ...overrides,
  }
}

const task = {
  id: '22222222-2222-2222-2222-222222222222',
  title: 'Review the numbers',
  description: null,
  status: 'todo' as const,
  priority: 'medium' as const,
  dueDate: null,
  categoryId: null,
  categoryName: null,
  createdAtUtc: '',
  updatedAtUtc: '',
  completedAtUtc: null,
  isOverdue: false,
}

describe('useEmailStore: inbox', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(getStatus).mockResolvedValue(googleStatus)
    vi.mocked(listMessages).mockResolvedValue({
      mode: 'fake',
      items: [makeListItem()],
      nextPageToken: 'next-token',
    })
    vi.mocked(getMessage).mockResolvedValue({ mode: 'fake', item: makeMessage() })
    vi.mocked(getThread).mockResolvedValue({ mode: 'fake', item: { id: 'thr1', messages: [makeMessage()] } })
    vi.mocked(getMessageSummary).mockResolvedValue(null)
    vi.mocked(getThreadSummary).mockResolvedValue(null)
  })

  it('loads the first page with the default label and keeps the next page token', async () => {
    const store = useEmailStore()

    await store.loadMessages()

    expect(listMessages).toHaveBeenCalledWith({ q: '', label: 'INBOX' })
    expect(store.items).toHaveLength(1)
    expect(store.nextPageToken).toBe('next-token')
    expect(store.mode).toBe('fake')
    expect(store.isFake).toBe(true)
    expect(store.hasMore).toBe(true)
    expect(store.loaded).toBe(true)
  })

  it('searches with the trimmed text and switches the label', async () => {
    const store = useEmailStore()

    await store.search('  quarterly  ')
    expect(listMessages).toHaveBeenLastCalledWith({ q: 'quarterly', label: 'INBOX' })
    expect(store.query).toBe('quarterly')

    await store.setLabel('SENT')
    expect(listMessages).toHaveBeenLastCalledWith({ q: 'quarterly', label: 'SENT' })
    expect(store.label).toBe('SENT')
  })

  it('appends the next page and replaces the token', async () => {
    const store = useEmailStore()
    await store.loadMessages()

    vi.mocked(listMessages).mockResolvedValueOnce({
      mode: 'fake',
      items: [makeListItem({ id: 'msg2' })],
      nextPageToken: null,
    })
    await store.loadMore()

    expect(listMessages).toHaveBeenLastCalledWith({ q: '', label: 'INBOX', pageToken: 'next-token' })
    expect(store.items.map((item) => item.id)).toEqual(['msg1', 'msg2'])
    expect(store.nextPageToken).toBeNull()
    expect(store.hasMore).toBe(false)
  })

  it('keeps an ApiError when the list fails and stays unloaded', async () => {
    vi.mocked(listMessages).mockRejectedValueOnce(new ApiError('Gmail is unavailable.', { status: 503 }))
    const store = useEmailStore()

    await store.loadMessages()

    expect(store.error?.status).toBe(503)
    expect(store.loaded).toBe(false)
  })

  it('drops a stale list answer', async () => {
    const store = useEmailStore()
    let resolveFirst: (value: Awaited<ReturnType<typeof listMessages>>) => void = () => {}
    vi.mocked(listMessages).mockImplementationOnce(
      () => new Promise((resolve) => (resolveFirst = resolve)),
    )

    const first = store.loadMessages({ q: 'old' })
    vi.mocked(listMessages).mockResolvedValueOnce({
      mode: 'fake',
      items: [makeListItem({ id: 'new' })],
      nextPageToken: null,
    })
    await store.loadMessages({ q: 'new' })

    resolveFirst({ mode: 'fake', items: [makeListItem({ id: 'old' })], nextPageToken: null })
    await first

    expect(store.items.map((item) => item.id)).toEqual(['new'])
  })
})

describe('useEmailStore: message and AI', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(getMessage).mockResolvedValue({ mode: 'fake', item: makeMessage() })
    vi.mocked(getThread).mockResolvedValue({ mode: 'fake', item: { id: 'thr1', messages: [makeMessage()] } })
    vi.mocked(getMessageSummary).mockResolvedValue(null)
    vi.mocked(getThreadSummary).mockResolvedValue(null)
  })

  it('opens a message, its thread and the stored summaries', async () => {
    vi.mocked(getMessageSummary).mockResolvedValue(makeSummary())
    const store = useEmailStore()

    await store.openMessage('msg1')

    expect(getMessage).toHaveBeenCalledWith('msg1')
    expect(getThread).toHaveBeenCalledWith('thr1')
    expect(store.selected?.id).toBe('msg1')
    expect(store.thread?.messages).toHaveLength(1)
    expect(store.summaries.message?.summary).toContain('quarterly')
  })

  it('keeps the message when the thread fails', async () => {
    vi.mocked(getThread).mockRejectedValueOnce(new ApiError('Thread not found.', { status: 404 }))
    const store = useEmailStore()

    await store.openMessage('msg1')

    expect(store.selected?.id).toBe('msg1')
    expect(store.thread).toBeNull()
    expect(store.threadError?.status).toBe(404)
    expect(store.messageError).toBeNull()
  })

  it('summarizes a message with a loading state that does not touch the list', async () => {
    const store = useEmailStore()
    await store.openMessage('msg1')

    let resolveSummary: (value: EmailSummaryResponse) => void = () => {}
    vi.mocked(summarizeMessage).mockImplementation(
      () => new Promise((resolve) => (resolveSummary = resolve)),
    )

    const running = store.summarize('message')
    expect(store.summaryLoading.message).toBe(true)
    expect(store.summaryLoading.thread).toBe(false)

    resolveSummary(makeSummary({ summary: 'Fresh summary.' }))
    await running

    expect(summarizeMessage).toHaveBeenCalledWith('msg1')
    expect(store.summaryLoading.message).toBe(false)
    expect(store.summaries.message?.summary).toBe('Fresh summary.')
    expect(store.summaries.message?.model).toBe('subq-savant-1.4')
  })

  it('summarizes the thread by its thread id and keeps a failure separate', async () => {
    const store = useEmailStore()
    await store.openMessage('msg1')
    vi.mocked(summarizeThread).mockResolvedValue(makeSummary({ summary: 'Thread summary.' }))

    await store.summarize('thread')
    expect(summarizeThread).toHaveBeenCalledWith('thr1')
    expect(store.summaries.thread?.summary).toBe('Thread summary.')

    vi.mocked(summarizeThread).mockRejectedValueOnce(new ApiError('unavailable', { status: 503 }))
    await store.summarize('thread')
    expect(store.summaryError.thread?.status).toBe(503)
    // The message summary is untouched.
    expect(store.summaries.message).toBeNull()
  })

  it('proposes action items with one card state each', async () => {
    vi.mocked(proposeActionItems).mockResolvedValue({
      mode: 'fake',
      items: [
        { title: 'Review the numbers', dueDate: '2026-12-10', notes: null },
        { title: 'Reply to Ada', dueDate: null, notes: 'Short answer' },
      ],
    })
    const store = useEmailStore()
    await store.openMessage('msg1')

    await store.findActionItems()

    expect(proposeActionItems).toHaveBeenCalledWith('msg1')
    expect(store.proposals).toHaveLength(2)
    expect(store.cardStates).toHaveLength(2)
    expect(store.cardStates[0].task).toBeNull()
  })

  it('clears the cards and keeps the 502 when the AI answer is unreadable', async () => {
    vi.mocked(proposeActionItems).mockRejectedValueOnce(
      new ApiError('The AI answer could not be read', { status: 502 }),
    )
    const store = useEmailStore()
    await store.openMessage('msg1')

    await store.findActionItems()

    expect(store.proposals).toEqual([])
    expect(store.cardStates).toEqual([])
    expect(store.proposalsError?.status).toBe(502)
  })

  it('accepts a card once: the task is created and the card carries it', async () => {
    vi.mocked(proposeActionItems).mockResolvedValue({
      mode: 'fake',
      items: [{ title: 'Review the numbers', dueDate: '2026-12-10', notes: null }],
    })
    vi.mocked(acceptActionItem).mockResolvedValue(task)
    const store = useEmailStore()
    await store.openMessage('msg1')
    await store.findActionItems()

    await store.acceptCard(0, { title: 'Review the numbers', dueDate: '2026-12-10' })
    await store.acceptCard(0, { title: 'Review the numbers', dueDate: '2026-12-10' })

    expect(acceptActionItem).toHaveBeenCalledTimes(1)
    expect(acceptActionItem).toHaveBeenCalledWith({
      title: 'Review the numbers',
      dueDate: '2026-12-10',
      notes: null,
      sourceMessageId: 'msg1',
    })
    expect(store.cardStates[0].task?.id).toBe(task.id)
    expect(store.cardStates[0].accepting).toBe(false)
  })

  it('keeps every 400 field error of an accept on the card', async () => {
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
    const store = useEmailStore()
    await store.openMessage('msg1')
    await store.findActionItems()

    await store.acceptCard(0, { title: '', dueDate: 'not-a-date' })

    expect(store.cardStates[0].task).toBeNull()
    expect(Object.keys(store.cardStates[0].fieldErrors).sort()).toEqual([
      'dueDate',
      'sourceMessageId',
      'title',
    ])
  })
})

describe('useEmailStore: drafts', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(getMessage).mockResolvedValue({ mode: 'fake', item: makeMessage() })
    vi.mocked(getThread).mockResolvedValue({ mode: 'fake', item: { id: 'thr1', messages: [makeMessage()] } })
    vi.mocked(getMessageSummary).mockResolvedValue(null)
    vi.mocked(getThreadSummary).mockResolvedValue(null)
  })

  it('lists drafts by status and opens one', async () => {
    vi.mocked(listDrafts).mockResolvedValue([makeDraft()])
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    const store = useEmailStore()

    await store.loadDrafts('proposed')
    await store.openDraft('draft-1')

    expect(listDrafts).toHaveBeenCalledWith('proposed')
    expect(store.drafts).toHaveLength(1)
    expect(getDraft).toHaveBeenCalledWith('draft-1')
    expect(store.currentDraft?.status).toBe('proposed')
  })

  it('creates a reply draft from a message and opens it', async () => {
    vi.mocked(suggestReplyDraft).mockResolvedValue(makeDraft())
    const store = useEmailStore()

    const draft = await store.createReplyDraft('msg1')

    expect(suggestReplyDraft).toHaveBeenCalledWith('msg1')
    expect(draft?.id).toBe(makeDraft().id)
    expect(store.currentDraft?.id).toBe(makeDraft().id)
    expect(store.drafts[0].id).toBe(makeDraft().id)
    expect(store.draftIsProposed).toBe(true)
  })

  it('saves an edit and keeps every field error of a 400', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(updateDraft).mockResolvedValue(makeDraft({ body: 'Edited.' }))
    const store = useEmailStore()
    await store.openDraft('draft-1')

    await store.saveDraft({ to: 'ada@example.com', subject: 'Re: Quarterly numbers', body: 'Edited.' })
    expect(store.currentDraft?.body).toBe('Edited.')

    vi.mocked(updateDraft).mockRejectedValueOnce(
      new ApiError('validation', {
        status: 400,
        errors: { to: ['Recipient must be one valid email address.'], body: ['Body is required.'] },
      }),
    )
    await store.saveDraft({ to: 'bad', subject: 's', body: '' })

    expect(Object.keys(store.draftFieldErrors).sort()).toEqual(['body', 'to'])
    expect(store.draftOtherErrors).toEqual([])
  })

  it('marks the draft created only when the server says created, keeping its message', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(approveDraft).mockResolvedValue({
      id: makeDraft().id,
      status: 'created',
      gmailDraftId: 'gmail-draft-1',
      errorCode: null,
      message: 'Draft saved in Gmail. It was not sent.',
    })
    const store = useEmailStore()
    await store.openDraft('draft-1')

    await store.approveCurrentDraft()

    expect(approveDraft).toHaveBeenCalledWith(makeDraft().id)
    expect(store.currentDraft?.status).toBe('created')
    expect(store.drafts[0].status).toBe('created')
    expect(store.draftDecision?.response?.message).toBe('Draft saved in Gmail. It was not sent.')
    expect(store.draftDecision?.response?.gmailDraftId).toBe('gmail-draft-1')
  })

  it('never marks the draft created when a 200 body says failed', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(approveDraft).mockResolvedValue({
      id: makeDraft().id,
      status: 'failed',
      gmailDraftId: null,
      errorCode: 'gmail_500',
      message: 'The draft was not created in Gmail.',
    })
    const store = useEmailStore()
    await store.openDraft('draft-1')

    await store.approveCurrentDraft()

    expect(store.currentDraft?.status).toBe('failed')
    expect(store.drafts[0].status).toBe('failed')
    expect(store.draftDecision?.response?.errorCode).toBe('gmail_500')
    expect(store.draftDecision?.response?.gmailDraftId).toBeNull()
  })

  it('keeps the proposed state and the conflict when approve answers 409', async () => {
    vi.mocked(getDraft).mockResolvedValueOnce(makeDraft()).mockResolvedValueOnce(makeDraft())
    vi.mocked(approveDraft).mockRejectedValue(
      new ApiError('Draft is not proposed.', { status: 409, detail: 'Already decided.' }),
    )
    const store = useEmailStore()
    await store.openDraft('draft-1')

    await store.approveCurrentDraft()

    expect(store.currentDraft?.status).toBe('proposed')
    expect(store.draftDecision?.error?.status).toBe(409)
    // A 409 reloads the stored draft instead of guessing its state.
    expect(getDraft).toHaveBeenCalledTimes(2)
  })

  it('keeps the proposed state when approve answers 500', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(approveDraft).mockRejectedValue(new ApiError('Server error', { status: 500 }))
    const store = useEmailStore()
    await store.openDraft('draft-1')

    await store.approveCurrentDraft()

    expect(store.currentDraft?.status).toBe('proposed')
    expect(store.drafts[0].status).toBe('proposed')
    expect(store.draftDecision?.error?.status).toBe(500)
  })

  it('rejects a proposed draft and keeps the decision', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(rejectDraft).mockResolvedValue({
      id: makeDraft().id,
      status: 'rejected',
      gmailDraftId: null,
      errorCode: null,
      message: 'The draft was rejected. Nothing was created in Gmail.',
    })
    const store = useEmailStore()
    await store.openDraft('draft-1')

    await store.rejectCurrentDraft()

    expect(store.currentDraft?.status).toBe('rejected')
    expect(store.draftDecision?.response?.status).toBe('rejected')
  })
})

describe('useEmailStore: Google connection', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('loads the status and reports a reconnect', async () => {
    vi.mocked(getStatus).mockResolvedValue({
      ...googleStatus,
      connected: false,
      status: 'reconnectNeeded',
      reconnectReason: 'The authorization expired.',
    })
    const store = useEmailStore()

    await store.loadGoogleStatus()

    expect(store.googleStatus?.status).toBe('reconnectNeeded')
    expect(store.needsReconnect).toBe(true)
    expect(store.needsGoogle).toBe(true)
  })

  it('returns the consent URL of startConnect', async () => {
    vi.mocked(startConnect).mockResolvedValue({
      authorizationUrl: 'https://accounts.google.com/o/oauth2/v2/auth?x=1',
    })
    const store = useEmailStore()

    const url = await store.startGoogleConnect()

    expect(url).toContain('accounts.google.com')
  })

  it('keeps the 409 of fake mode as an error and returns null', async () => {
    vi.mocked(startConnect).mockRejectedValue(
      new ApiError('Google is not configured.', { status: 409 }),
    )
    const store = useEmailStore()

    const url = await store.startGoogleConnect()

    expect(url).toBeNull()
    expect(store.googleError?.status).toBe(409)
  })

  it('disconnects and reloads the status', async () => {
    vi.mocked(disconnect).mockResolvedValue(undefined)
    vi.mocked(getStatus).mockResolvedValue({
      ...googleStatus,
      connected: false,
      status: 'notConnected',
      accountEmail: null,
    })
    const store = useEmailStore()

    await store.disconnectGoogleAccount()

    expect(disconnect).toHaveBeenCalled()
    expect(getStatus).toHaveBeenCalled()
    expect(store.googleStatus?.connected).toBe(false)
  })
})
