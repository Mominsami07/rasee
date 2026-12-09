import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { describeError, useAssistantStore } from '../assistant'
import { ApiError } from '../../services/http'
import {
  approveAction,
  createConversation,
  deleteConversation,
  getAssistantStatus,
  getConversation,
  listActions,
  listConversations,
  rejectAction,
  sendMessage,
  type AssistantAction,
  type Conversation,
  type MessageResponse,
} from '../../services/assistantApi'

vi.mock('../../services/assistantApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../services/assistantApi')>()
  return {
    ...actual,
    getAssistantStatus: vi.fn(),
    listConversations: vi.fn(),
    createConversation: vi.fn(),
    getConversation: vi.fn(),
    deleteConversation: vi.fn(),
    sendMessage: vi.fn(),
    listActions: vi.fn(),
    approveAction: vi.fn(),
    rejectAction: vi.fn(),
  }
})

const conversationId = '11111111-1111-1111-1111-111111111111'
const actionId = '22222222-2222-2222-2222-222222222222'

function makeMessage(overrides: Partial<MessageResponse> = {}): MessageResponse {
  return {
    id: '44444444-4444-4444-4444-444444444444',
    sequence: 1,
    role: 'user',
    content: 'Plan my day',
    toolCalls: null,
    toolCallId: null,
    createdAtUtc: '2026-12-08T10:00:00Z',
    ...overrides,
  }
}

function makeAction(overrides: Partial<AssistantAction> = {}): AssistantAction {
  return {
    id: actionId,
    conversationId,
    messageId: '33333333-3333-3333-3333-333333333333',
    toolCallId: 'call_a',
    toolName: 'delete_task',
    arguments: { id: 'task-1' },
    risk: 'requiresApproval',
    status: 'pendingApproval',
    result: null,
    errors: null,
    description: 'Waiting for the user.',
    createdAtUtc: '2026-12-08T10:00:00Z',
    decidedAtUtc: null,
    ...overrides,
  }
}

function makeConversation(overrides: Partial<Conversation> = {}): Conversation {
  return {
    id: conversationId,
    title: 'Plan my day',
    createdAtUtc: '2026-12-08T10:00:00Z',
    updatedAtUtc: '2026-12-08T10:00:00Z',
    messages: [makeMessage()],
    actions: [],
    ...overrides,
  }
}

const configured = { configured: true, model: 'subq-savant-1.4', reason: null }

describe('useAssistantStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(getAssistantStatus).mockResolvedValue(configured)
    vi.mocked(listConversations).mockResolvedValue([])
    vi.mocked(getConversation).mockResolvedValue(makeConversation())
  })

  it('reads the status and keeps the not-configured reason', async () => {
    vi.mocked(getAssistantStatus).mockResolvedValue({
      configured: false,
      model: 'subq-savant-1.4',
      reason: 'No API key.',
    })
    const store = useAssistantStore()

    await store.loadStatus()

    expect(store.status?.configured).toBe(false)
    expect(store.status?.reason).toBe('No API key.')
    expect(store.isConfigured).toBe(false)
  })

  it('assumes configured until the status says otherwise', () => {
    const store = useAssistantStore()
    expect(store.isConfigured).toBe(true)
  })

  it('loads the conversation list', async () => {
    vi.mocked(listConversations).mockResolvedValue([
      { id: 'b', title: 'Older', createdAtUtc: '', updatedAtUtc: '2026-12-08T09:00:00Z' },
      { id: 'a', title: 'Newer', createdAtUtc: '', updatedAtUtc: '2026-12-08T10:00:00Z' },
    ])
    const store = useAssistantStore()

    await store.loadConversations()

    expect(store.conversations.map((item) => item.title)).toEqual(['Older', 'Newer'])
    expect(store.conversationsLoaded).toBe(true)
  })

  it('keeps an ApiError when the list fails', async () => {
    vi.mocked(listConversations).mockRejectedValueOnce(new ApiError('API down', { status: 500 }))
    const store = useAssistantStore()

    await store.loadConversations()

    expect(store.conversationsError?.status).toBe(500)
    expect(store.conversationsLoaded).toBe(false)
  })

  it('opens a conversation by id (deep link)', async () => {
    const store = useAssistantStore()

    await store.openConversation(conversationId)

    expect(getConversation).toHaveBeenCalledWith(conversationId)
    expect(store.current?.id).toBe(conversationId)
    expect(store.current?.messages).toHaveLength(1)
    expect(store.conversations.map((item) => item.id)).toEqual([conversationId])
    expect(store.currentLoading).toBe(false)
  })

  it('stores an ApiError when the conversation cannot be loaded', async () => {
    vi.mocked(getConversation).mockRejectedValueOnce(
      new ApiError('Conversation not found.', { status: 404 }),
    )
    const store = useAssistantStore()

    await store.openConversation(conversationId)

    expect(store.currentError?.status).toBe(404)
    expect(store.current).toBeNull()
  })

  it('creates a conversation and makes it current', async () => {
    const created = makeConversation({ messages: [], title: 'New conversation' })
    vi.mocked(createConversation).mockResolvedValue(created)
    const store = useAssistantStore()

    const id = await store.startConversation()

    expect(id).toBe(conversationId)
    expect(store.current?.id).toBe(conversationId)
    expect(store.conversations[0].id).toBe(conversationId)
  })

  it('deletes a conversation and drops it from the list', async () => {
    vi.mocked(listConversations).mockResolvedValue([
      { id: conversationId, title: 'Plan my day', createdAtUtc: '', updatedAtUtc: '' },
    ])
    vi.mocked(deleteConversation).mockResolvedValue(undefined)
    const store = useAssistantStore()
    await store.loadConversations()
    await store.openConversation(conversationId)

    await store.removeConversation(conversationId)

    expect(deleteConversation).toHaveBeenCalledWith(conversationId)
    expect(store.conversations).toEqual([])
    expect(store.current).toBeNull()
  })

  it('replaces the optimistic message with the stored turn on success', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)

    const assistantMessage = makeMessage({
      id: 'stored-assistant',
      sequence: 3,
      role: 'assistant',
      content: 'Here is your plan.',
    })
    const action = makeAction({ status: 'executed', risk: 'write', toolName: 'create_task' })
    let resolveSend: (value: Awaited<ReturnType<typeof sendMessage>>) => void = () => {}
    vi.mocked(sendMessage).mockImplementation(
      () => new Promise((resolve) => (resolveSend = resolve)),
    )

    const sending = store.send('  Plan it  ')
    expect(store.sending).toBe(true)
    expect(store.pendingMessage?.text).toBe('Plan it')

    resolveSend({
      userMessage: makeMessage({ id: 'stored-user', sequence: 2, content: 'Plan it' }),
      assistantMessage,
      assistantMessages: [assistantMessage],
      actions: [action],
    })
    await sending

    expect(sendMessage).toHaveBeenCalledWith(conversationId, 'Plan it')
    expect(store.sending).toBe(false)
    expect(store.pendingMessage).toBeNull()
    expect(store.current?.messages.map((message) => message.id)).toEqual([
      '44444444-4444-4444-4444-444444444444',
      'stored-user',
      'stored-assistant',
    ])
    expect(store.current?.actions.map((item) => item.id)).toEqual([actionId])
  })

  it('replaces an action already in the conversation instead of duplicating it', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    store.current = makeConversation({ actions: [makeAction()] })

    vi.mocked(sendMessage).mockResolvedValue({
      userMessage: makeMessage({ id: 'stored-user', sequence: 2 }),
      assistantMessage: makeMessage({ id: 'stored-assistant', sequence: 3, role: 'assistant' }),
      assistantMessages: [makeMessage({ id: 'stored-assistant', sequence: 3, role: 'assistant' })],
      actions: [makeAction({ status: 'approvedExecuted' })],
    })

    await store.send('Next')

    expect(store.current?.actions).toHaveLength(1)
    expect(store.current?.actions[0].status).toBe('approvedExecuted')
  })

  it('keeps the text with the problem details when sending fails', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    vi.mocked(sendMessage).mockRejectedValue(
      new ApiError('AI assistant is unavailable.', { status: 503 }),
    )

    await store.send('Plan my day')

    expect(store.sending).toBe(false)
    expect(store.pendingMessage?.text).toBe('Plan my day')
    expect(store.pendingMessage?.error?.status).toBe(503)
    // The conversation keeps only what the server stored.
    expect(store.current?.messages).toHaveLength(1)
  })

  it('retries with the kept text and clears it on success', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    vi.mocked(sendMessage).mockRejectedValueOnce(new ApiError('boom', { status: 502 }))

    await store.send('Plan my day')
    expect(store.pendingMessage?.error?.status).toBe(502)

    vi.mocked(sendMessage).mockResolvedValueOnce({
      userMessage: makeMessage({ id: 'stored-user', sequence: 2 }),
      assistantMessage: makeMessage({ id: 'stored-assistant', sequence: 3, role: 'assistant' }),
      assistantMessages: [makeMessage({ id: 'stored-assistant', sequence: 3, role: 'assistant' })],
      actions: [],
    })

    await store.retry()

    expect(sendMessage).toHaveBeenCalledTimes(2)
    expect(sendMessage).toHaveBeenLastCalledWith(conversationId, 'Plan my day')
    expect(store.pendingMessage).toBeNull()
  })

  it('takes the new title of the open conversation from the refreshed list', async () => {
    const store = useAssistantStore()
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ messages: [], title: 'New conversation' }))
    await store.openConversation(conversationId)

    vi.mocked(sendMessage).mockResolvedValue({
      userMessage: makeMessage({ id: 'stored-user', sequence: 1, content: 'Plan my day' }),
      assistantMessage: makeMessage({ id: 'stored-assistant', sequence: 2, role: 'assistant', content: 'Sure.' }),
      assistantMessages: [makeMessage({ id: 'stored-assistant', sequence: 2, role: 'assistant', content: 'Sure.' })],
      actions: [],
    })
    vi.mocked(listConversations).mockResolvedValue([
      { id: conversationId, title: 'Plan my day', createdAtUtc: '', updatedAtUtc: '2026-12-08T10:01:00Z' },
    ])

    await store.send('Plan my day')
    // The title arrives with the list refresh that follows the turn.
    await vi.waitFor(() => expect(store.current?.title).toBe('Plan my day'))
    expect(store.conversations[0].title).toBe('Plan my day')
  })

  it('keeps the title when the list refresh fails', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    vi.mocked(sendMessage).mockResolvedValue({
      userMessage: makeMessage({ id: 'stored-user', sequence: 2 }),
      assistantMessage: makeMessage({ id: 'stored-assistant', sequence: 3, role: 'assistant', content: 'Ok.' }),
      assistantMessages: [makeMessage({ id: 'stored-assistant', sequence: 3, role: 'assistant', content: 'Ok.' })],
      actions: [],
    })
    vi.mocked(listConversations).mockRejectedValue(new ApiError('down', { status: 500 }))

    await store.send('Next')

    expect(store.current?.title).toBe('Plan my day')
    expect(store.conversationsError).toBeNull()
  })

  it('does not send an empty message or a second one while sending', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)

    await store.send('   ')
    expect(sendMessage).not.toHaveBeenCalled()

    let resolveSend: (value: Awaited<ReturnType<typeof sendMessage>>) => void = () => {}
    vi.mocked(sendMessage).mockImplementation(
      () => new Promise((resolve) => (resolveSend = resolve)),
    )
    const first = store.send('one')
    await store.send('two')
    expect(sendMessage).toHaveBeenCalledTimes(1)

    resolveSend({
      userMessage: makeMessage({ id: 'u2', sequence: 2 }),
      assistantMessage: makeMessage({ id: 'a2', sequence: 3, role: 'assistant' }),
      assistantMessages: [makeMessage({ id: 'a2', sequence: 3, role: 'assistant' })],
      actions: [],
    })
    await first
  })

  it('updates the card after a successful approval', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    store.current = makeConversation({ actions: [makeAction()] })
    vi.mocked(approveAction).mockResolvedValue(makeAction({ status: 'approvedExecuted' }))

    await store.approve(actionId)

    expect(approveAction).toHaveBeenCalledWith(actionId)
    expect(store.current?.actions[0].status).toBe('approvedExecuted')
    expect(store.isDeciding(actionId)).toBe(false)
  })

  it('disables both buttons while a decision is in flight', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    store.current = makeConversation({ actions: [makeAction()] })
    let resolveApprove: (value: AssistantAction) => void = () => {}
    vi.mocked(approveAction).mockImplementation(
      () => new Promise((resolve) => (resolveApprove = resolve)),
    )

    const deciding = store.approve(actionId)
    expect(store.isDeciding(actionId)).toBe(true)

    // A second click (approve or reject) is ignored while the first runs.
    await store.reject(actionId)
    expect(rejectAction).not.toHaveBeenCalled()

    resolveApprove(makeAction({ status: 'approvedExecuted' }))
    await deciding
    expect(store.isDeciding(actionId)).toBe(false)
  })

  it('reloads the action and shows a note after a 409', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    store.current = makeConversation({ actions: [makeAction()] })
    vi.mocked(approveAction).mockRejectedValue(
      new ApiError('Action is not pending approval.', { status: 409 }),
    )
    vi.mocked(listActions).mockResolvedValue([makeAction({ status: 'rejected' })])

    await store.approve(actionId)

    expect(listActions).toHaveBeenCalledWith(conversationId)
    expect(store.current?.actions[0].status).toBe('rejected')
    expect(store.actionNotices[actionId]).toBe('This action was already decided.')
  })

  it('keeps the card and reports a failed approval with its errors', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    store.current = makeConversation({ actions: [makeAction()] })
    const failed = makeAction({
      status: 'approvalFailed',
      errors: { id: ['The task no longer exists.'] },
    })
    vi.mocked(approveAction).mockResolvedValue(failed)

    await store.approve(actionId)

    expect(store.current?.actions[0].status).toBe('approvalFailed')
    expect(store.current?.actions[0].errors).toEqual({ id: ['The task no longer exists.'] })
  })

  it('records a transport error of a decision', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    store.current = makeConversation({ actions: [makeAction()] })
    vi.mocked(approveAction).mockRejectedValue(new ApiError('API down', { status: 500 }))

    await store.approve(actionId)

    expect(store.actionErrors[actionId]?.length).toBeGreaterThan(0)
    expect(store.current?.actions[0].status).toBe('pendingApproval')
  })

  it('rejects an action and keeps the final state', async () => {
    const store = useAssistantStore()
    await store.openConversation(conversationId)
    store.current = makeConversation({ actions: [makeAction()] })
    vi.mocked(rejectAction).mockResolvedValue(makeAction({ status: 'rejected' }))

    await store.reject(actionId)

    expect(rejectAction).toHaveBeenCalledWith(actionId)
    expect(store.current?.actions[0].status).toBe('rejected')
  })
})

describe('describeError', () => {
  it('explains the provider statuses and lists every field error', () => {
    const unavailable = describeError(new ApiError('down', { status: 503 }))
    expect(unavailable[0]).toContain('temporarily unavailable')

    const badKey = describeError(new ApiError('key', { status: 502 }))
    expect(badKey[0]).toContain('API key')

    const invalid = describeError(
      new ApiError('invalid', {
        status: 400,
        errors: { content: ['Message content is required.'], title: ['Too long.'] },
      }),
    )
    expect(invalid).toContain('content: Message content is required.')
    expect(invalid).toContain('title: Too long.')
  })
})
