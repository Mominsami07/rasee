import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import AssistantView from '../AssistantView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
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
  type SendMessageResponse,
} from '../../../services/assistantApi'
import { getTask } from '../../../services/tasksApi'
import { useSyncStore } from '../../../stores/sync'

vi.mock('../../../services/assistantApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/assistantApi')>()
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

vi.mock('../../../services/tasksApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/tasksApi')>()
  return { ...actual, getTask: vi.fn() }
})

const conversationId = '11111111-1111-1111-1111-111111111111'
const actionId = '22222222-2222-2222-2222-222222222222'
const otherConversationId = '99999999-9999-9999-9999-999999999999'

const configured = { configured: true, model: 'subq-savant-1.4', reason: null }

function makeMessage(overrides: Partial<MessageResponse> = {}): MessageResponse {
  return {
    id: '44444444-4444-4444-4444-444444444444',
    sequence: 1,
    role: 'user',
    content: 'Hello',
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
    arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001' },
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

async function mountAt(path: string, options: { attachTo?: HTMLElement } = {}) {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const pinia = createPinia()
  const wrapper = mount(AssistantView, {
    attachTo: options.attachTo,
    global: { plugins: [router, pinia] },
  })
  await flushPromises()
  return { wrapper, router, pinia }
}

describe('AssistantView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(getAssistantStatus).mockResolvedValue(configured)
    vi.mocked(listConversations).mockResolvedValue([
      { id: conversationId, title: 'Plan my day', createdAtUtc: '', updatedAtUtc: '2026-12-08T10:00:00Z' },
      { id: otherConversationId, title: 'Old chat', createdAtUtc: '', updatedAtUtc: '2026-12-01T10:00:00Z' },
    ])
    vi.mocked(getConversation).mockResolvedValue(makeConversation())
    vi.mocked(getTask).mockResolvedValue({
      id: 'aaaaaaaa-0000-0000-0000-000000000001',
      title: 'Buy milk',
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
    })
  })

  it('loads a conversation from a deep link and shows its messages', async () => {
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    expect(getConversation).toHaveBeenCalledWith(conversationId)
    expect(wrapper.find('[data-testid="chat-title"]').text()).toBe('Plan my day')
    expect(wrapper.find('[data-testid="chat-message-user"]').text()).toContain('Hello')
    expect(wrapper.find('[data-testid="message-log"]').attributes('aria-live')).toBe('polite')
  })

  it('lists the conversations newest first', async () => {
    const { wrapper } = await mountAt('/assistant')

    const items = wrapper.findAll('[data-testid="conversation-list"] li')
    expect(items[0].text()).toContain('Plan my day')
    expect(items[1].text()).toContain('Old chat')
  })

  it('hides tool messages and tool-call-only assistant messages', async () => {
    vi.mocked(getConversation).mockResolvedValue(
      makeConversation({
        messages: [
          makeMessage({ id: 'm1', sequence: 1, role: 'user', content: 'Delete the task' }),
          makeMessage({
            id: 'm2',
            sequence: 2,
            role: 'assistant',
            content: null,
            toolCalls: [{ id: 'call_a', name: 'delete_task', argumentsJson: '{}' }],
          }),
          makeMessage({
            id: 'm3',
            sequence: 3,
            role: 'tool',
            content: '{"status":"pending_approval"}',
            toolCallId: 'call_a',
          }),
          makeMessage({ id: 'm4', sequence: 4, role: 'assistant', content: 'It waits for you.' }),
        ],
        actions: [makeAction({ messageId: 'm2' })],
      }),
    )

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    expect(wrapper.findAll('[data-testid="chat-message-user"]')).toHaveLength(1)
    expect(wrapper.findAll('[data-testid="chat-message-assistant"]')).toHaveLength(1)
    expect(wrapper.text()).not.toContain('pending_approval')
    expect(wrapper.findAll('[data-testid="chat-message-tool"]')).toHaveLength(0)
  })

  it('renders HTML in an assistant answer as text, never as markup', async () => {
    vi.mocked(getConversation).mockResolvedValue(
      makeConversation({
        messages: [
          makeMessage({ id: 'a1', role: 'assistant', content: 'Line one\n<b>x</b> is not bold' }),
        ],
      }),
    )

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    const bubble = wrapper.find('[data-testid="chat-message-assistant"]')
    expect(bubble.text()).toContain('<b>x</b> is not bold')
    expect(bubble.find('b').exists()).toBe(false)
  })

  it('shows an approved-executed card after the decision', async () => {
    vi.mocked(getConversation).mockResolvedValue(
      makeConversation({ actions: [makeAction({ status: 'executed', toolName: 'create_task', arguments: { title: 'Buy milk' } })] }),
    )

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    const card = wrapper.find(`[data-testid="action-card-${actionId}"]`)
    expect(card.find('[data-testid="action-badge"]').text()).toBe('Done')
    expect(card.text()).toContain('create_task')
    expect(card.text()).toContain('Buy milk')
  })

  it('shows the error messages of a failed action', async () => {
    vi.mocked(getConversation).mockResolvedValue(
      makeConversation({
        actions: [
          makeAction({ status: 'failed', errors: { title: ['Title is required.'] }, result: null }),
        ],
      }),
    )

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    const card = wrapper.find(`[data-testid="action-card-${actionId}"]`)
    expect(card.find('[data-testid="action-badge"]').text()).toBe('Failed')
    expect(card.find('[data-testid="action-errors"]').text()).toContain('Title is required.')
  })

  it('shows a pending card with named buttons and disables both while deciding', async () => {
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ actions: [makeAction()] }))
    let resolveApprove: (value: AssistantAction) => void = () => {}
    vi.mocked(approveAction).mockImplementation(
      () => new Promise((resolve) => (resolveApprove = resolve)),
    )

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    const card = () => wrapper.find(`[data-testid="action-card-${actionId}"]`)
    expect(card().find('[data-testid="action-badge"]').text()).toBe('Waiting for your approval')
    // R-05: short visible labels; the accessible names still carry the tool.
    const approve = wrapper.find('[data-testid="action-approve"]')
    expect(approve.text()).toBe('Approve')
    expect(approve.attributes('aria-label')).toBe('Approve delete_task')
    expect(wrapper.find('[data-testid="action-reject"]').text()).toBe('Reject')
    expect(wrapper.find('[data-testid="action-reject"]').attributes('aria-label')).toBe(
      'Reject delete_task',
    )

    await approve.trigger('click')
    expect(card().find('[data-testid="action-approve"]').attributes('disabled')).toBeDefined()
    expect(card().find('[data-testid="action-reject"]').attributes('disabled')).toBeDefined()

    resolveApprove(makeAction({ status: 'approvedExecuted' }))
    await flushPromises()

    expect(card().find('[data-testid="action-badge"]').text()).toBe('Approved and done')
    expect(card().find('[data-testid="action-approve"]').exists()).toBe(false)
  })

  it('rejects a pending action', async () => {
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ actions: [makeAction()] }))
    vi.mocked(rejectAction).mockResolvedValue(makeAction({ status: 'rejected' }))

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)
    await wrapper.find('[data-testid="action-reject"]').trigger('click')
    await flushPromises()

    expect(rejectAction).toHaveBeenCalledWith(actionId)
    const card = wrapper.find(`[data-testid="action-card-${actionId}"]`)
    expect(card.find('[data-testid="action-badge"]').text()).toBe('Rejected')
    expect(card.find('[data-testid="action-approve"]').exists()).toBe(false)
  })

  it('reloads the action after a 409 and says it was already decided', async () => {
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ actions: [makeAction()] }))
    vi.mocked(approveAction).mockRejectedValue(
      new ApiError('Action is not pending approval.', { status: 409 }),
    )
    vi.mocked(listActions).mockResolvedValue([makeAction({ status: 'rejected' })])

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)
    await wrapper.find('[data-testid="action-approve"]').trigger('click')
    await flushPromises()

    const card = wrapper.find(`[data-testid="action-card-${actionId}"]`)
    expect(card.find('[data-testid="action-badge"]').text()).toBe('Rejected')
    expect(card.find('[data-testid="action-notice"]').text()).toBe('This action was already decided.')
  })

  it('does not send a chat message when approving', async () => {
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ actions: [makeAction()] }))
    vi.mocked(approveAction).mockResolvedValue(makeAction({ status: 'approvedExecuted' }))

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)
    await wrapper.find('[data-testid="action-approve"]').trigger('click')
    await flushPromises()

    expect(sendMessage).not.toHaveBeenCalled()
  })

  it('sends on Enter but inserts a newline on Shift+Enter', async () => {
    vi.mocked(sendMessage).mockResolvedValue({
      userMessage: makeMessage({ id: 'u2', sequence: 2, content: 'Hi' }),
      assistantMessage: makeMessage({ id: 'a2', sequence: 3, role: 'assistant', content: 'Hello!' }),
      assistantMessages: [makeMessage({ id: 'a2', sequence: 3, role: 'assistant', content: 'Hello!' })],
      actions: [],
    })
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)
    const input = wrapper.find('[data-testid="message-input"]')

    await input.setValue('Hi')
    await input.trigger('keydown', { key: 'Enter', shiftKey: true })
    await flushPromises()
    expect(sendMessage).not.toHaveBeenCalled()

    await input.trigger('keydown', { key: 'Enter', shiftKey: false })
    await flushPromises()

    expect(sendMessage).toHaveBeenCalledWith(conversationId, 'Hi')
    expect(wrapper.find('[data-testid="chat-message-assistant"]').text()).toContain('Hello!')
  })

  it('keeps the text with a retry when sending fails', async () => {
    vi.mocked(sendMessage).mockRejectedValue(
      new ApiError('AI assistant is unavailable.', { status: 503 }),
    )
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    await wrapper.find('[data-testid="message-input"]').setValue('Plan it')
    await wrapper.find('[data-testid="send-message"]').trigger('submit')
    await flushPromises()

    const pending = wrapper.find('[data-testid="pending-message"]')
    expect(pending.text()).toContain('Plan it')
    expect(pending.find('[data-testid="pending-failed"]').text()).toBe('Not sent')
    expect(pending.text()).toContain('temporarily unavailable')

    vi.mocked(sendMessage).mockResolvedValueOnce({
      userMessage: makeMessage({ id: 'u2', sequence: 2, content: 'Plan it' }),
      assistantMessage: makeMessage({ id: 'a2', sequence: 3, role: 'assistant', content: 'Planned.' }),
      assistantMessages: [makeMessage({ id: 'a2', sequence: 3, role: 'assistant', content: 'Planned.' })],
      actions: [],
    })
    await pending.find('[data-testid="retry-message"]').trigger('click')
    await flushPromises()

    expect(sendMessage).toHaveBeenCalledTimes(2)
    expect(wrapper.find('[data-testid="pending-message"]').exists()).toBe(false)
  })

  it('shows a banner and disables the input when the assistant is not configured', async () => {
    vi.mocked(getAssistantStatus).mockResolvedValue({
      configured: false,
      model: 'subq-savant-1.4',
      reason: 'No API key.',
    })

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    expect(wrapper.find('[data-testid="assistant-not-configured"]').text()).toContain('No API key.')
    expect(wrapper.find('[data-testid="message-input"]').attributes('disabled')).toBeDefined()
    // The conversation list still works.
    expect(wrapper.find('[data-testid="conversation-list"]').exists()).toBe(true)
  })

  it('keeps the character counter and the 8000 character limit', async () => {
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)
    const input = wrapper.find('[data-testid="message-input"]')

    expect(input.attributes('maxlength')).toBe('8000')
    expect(wrapper.find('[data-testid="character-counter"]').text()).toBe('0 / 8000')

    await input.setValue('abc')
    expect(wrapper.find('[data-testid="character-counter"]').text()).toBe('3 / 8000')
  })

  it('returns the focus to the input after sending', async () => {
    vi.mocked(sendMessage).mockResolvedValue({
      userMessage: makeMessage({ id: 'u2', sequence: 2, content: 'Hi' }),
      assistantMessage: makeMessage({ id: 'a2', sequence: 3, role: 'assistant', content: 'Hello!' }),
      assistantMessages: [makeMessage({ id: 'a2', sequence: 3, role: 'assistant', content: 'Hello!' })],
      actions: [],
    })
    // Attached to the document so the focus assertion works.
    const { wrapper } = await mountAt(`/assistant/${conversationId}`, { attachTo: document.body })
    const input = wrapper.find('[data-testid="message-input"]')

    await input.setValue('Hi')
    await input.trigger('keydown', { key: 'Enter' })
    await flushPromises()

    expect(document.activeElement).toBe(input.element)
  })

  it('updates the chat header title after the first message', async () => {
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ messages: [], title: 'New conversation' }))
    vi.mocked(sendMessage).mockResolvedValue({
      userMessage: makeMessage({ id: 'u1', sequence: 1, content: 'Plan my day' }),
      assistantMessage: makeMessage({ id: 'a1', sequence: 2, role: 'assistant', content: 'Sure.' }),
      assistantMessages: [makeMessage({ id: 'a1', sequence: 2, role: 'assistant', content: 'Sure.' })],
      actions: [],
    })
    vi.mocked(listConversations).mockResolvedValue([
      { id: conversationId, title: 'Plan my day', createdAtUtc: '', updatedAtUtc: '2026-12-08T10:01:00Z' },
    ])

    const { wrapper } = await mountAt(`/assistant/${conversationId}`)
    expect(wrapper.find('[data-testid="chat-title"]').text()).toBe('New conversation')

    await wrapper.find('[data-testid="message-input"]').setValue('Plan my day')
    await wrapper.find('[data-testid="send-message"]').trigger('submit')
    await flushPromises()
    await vi.waitFor(() =>
      expect(wrapper.find('[data-testid="chat-title"]').text()).toBe('Plan my day'),
    )
  })

  it('asks before deleting a conversation', async () => {
    vi.mocked(deleteConversation).mockResolvedValue(undefined)
    const { wrapper } = await mountAt('/assistant')

    await wrapper.find('[data-testid="delete-conversation"]').trigger('click')
    expect(wrapper.find('[data-testid="delete-confirmation"]').exists()).toBe(true)
    expect(deleteConversation).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="delete-confirm"]').trigger('click')
    await flushPromises()

    expect(deleteConversation).toHaveBeenCalledWith(conversationId)
  })

  it('cancels a deletion', async () => {
    const { wrapper } = await mountAt('/assistant')

    await wrapper.find('[data-testid="delete-conversation"]').trigger('click')
    await wrapper.find('[data-testid="delete-cancel"]').trigger('click')

    expect(wrapper.find('[data-testid="delete-confirmation"]').exists()).toBe(false)
    expect(deleteConversation).not.toHaveBeenCalled()
  })

  it('shows the backend validation errors of a rejected message', async () => {
    vi.mocked(sendMessage).mockRejectedValue(
      new ApiError('rejected', {
        status: 400,
        errors: { content: ['Message content must be at most 8000 characters.'] },
      }),
    )
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    await wrapper.find('[data-testid="message-input"]').setValue('Too long')
    await wrapper.find('[data-testid="send-message"]').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="pending-message"]').text()).toContain(
      'content: Message content must be at most 8000 characters.',
    )
  })

  // --- R-05: the drawer -----------------------------------------------------
  it('creates and selects a conversation with "+ New"', async () => {
    const created: Conversation = makeConversation({
      id: otherConversationId,
      title: 'New conversation',
      messages: [],
    })
    vi.mocked(createConversation).mockResolvedValue(created)
    vi.mocked(getConversation).mockResolvedValue(created)
    const { wrapper, router } = await mountAt('/assistant')

    expect(wrapper.find('[data-testid="new-conversation"]').text()).toBe('+ New')
    await wrapper.find('[data-testid="new-conversation"]').trigger('click')
    await flushPromises()

    expect(createConversation).toHaveBeenCalledTimes(1)
    expect(router.currentRoute.value.path).toBe(`/assistant/${otherConversationId}`)
    expect(getConversation).toHaveBeenCalledWith(otherConversationId)
  })

  it('tints the open ThreadItem and keeps the full title in the title attribute', async () => {
    const longTitle = 'A very long conversation title that is cut in the drawer with an ellipsis'
    vi.mocked(listConversations).mockResolvedValue([
      { id: conversationId, title: longTitle, createdAtUtc: '', updatedAtUtc: '2026-12-08T10:00:00Z' },
      { id: otherConversationId, title: 'Old chat', createdAtUtc: '', updatedAtUtc: '2026-12-01T10:00:00Z' },
    ])
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ title: longTitle }))
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    const items = wrapper.findAll('[data-testid="thread-item"]')
    expect(items).toHaveLength(2)
    expect(items[0].attributes('aria-current')).toBe('page')
    expect(items[0].classes()).toContain('bg-primary-soft')
    expect(items[0].classes()).toContain('truncate')
    expect(items[0].attributes('title')).toBe(longTitle)
    expect(items[1].attributes('aria-current')).toBeUndefined()
    expect(items[1].classes()).not.toContain('bg-primary-soft')
  })

  it('shows the model line in the drawer', async () => {
    const { wrapper } = await mountAt('/assistant')

    expect(wrapper.find('[data-testid="assistant-model"]').text()).toContain('subq-savant-1.4')
  })

  it('confirms a delete, then selects the next conversation (none left: the empty chat)', async () => {
    vi.mocked(deleteConversation).mockResolvedValue(undefined)
    const { wrapper, router } = await mountAt(`/assistant/${conversationId}`)

    const trash = wrapper
      .find(`[data-testid="conversation-${conversationId}"] [data-testid="delete-conversation"]`)
    expect(trash.attributes('aria-label')).toBe('Delete conversation Plan my day')
    await trash.trigger('click')
    expect(wrapper.find('[data-testid="delete-confirmation"]').exists()).toBe(true)
    expect(deleteConversation).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="delete-cancel"]').trigger('click')
    expect(wrapper.find('[data-testid="delete-confirmation"]').exists()).toBe(false)
    expect(deleteConversation).not.toHaveBeenCalled()

    await trash.trigger('click')
    await wrapper.find('[data-testid="delete-confirm"]').trigger('click')
    await flushPromises()

    expect(deleteConversation).toHaveBeenCalledWith(conversationId)
    // The other conversation is selected; with an empty list the route is the plain chat.
    expect(router.currentRoute.value.path).toBe(`/assistant/${otherConversationId}`)
  })

  // --- R-05: the header warning ---------------------------------------------
  it('warns in the header while actions wait for approval', async () => {
    const secondAction = makeAction({ id: '55555555-5555-5555-5555-555555555555' })
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ actions: [makeAction()] }))
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    expect(wrapper.find('[data-testid="approval-warning"]').text()).toBe(
      '⧗ One action waits for your approval below.',
    )

    vi.mocked(getConversation).mockResolvedValue(
      makeConversation({ actions: [makeAction(), secondAction] }),
    )
    const second = await mountAt(`/assistant/${conversationId}`)
    expect(second.wrapper.find('[data-testid="approval-warning"]').text()).toBe(
      '⧗ 2 actions wait for your approval below.',
    )

    vi.mocked(getConversation).mockResolvedValue(makeConversation({ actions: [] }))
    const none = await mountAt(`/assistant/${conversationId}`)
    expect(none.wrapper.find('[data-testid="approval-warning"]').exists()).toBe(false)
  })

  // --- R-05: the diff, the outcomes and the stale marks ----------------------
  it('diffs a task update against the current task, fetched once, and marks tasks and plan stale after an approve', async () => {
    vi.mocked(getConversation).mockResolvedValue(
      makeConversation({
        actions: [
          makeAction({
            toolName: 'update_task',
            arguments: {
              id: 'aaaaaaaa-0000-0000-0000-000000000001',
              title: 'Buy milk',
              priority: 'high',
              status: 'todo',
            },
          }),
        ],
      }),
    )
    vi.mocked(approveAction).mockResolvedValue(
      makeAction({ toolName: 'update_task', status: 'approvedExecuted' }),
    )
    const { wrapper, pinia } = await mountAt(`/assistant/${conversationId}`)

    expect(getTask).toHaveBeenCalledTimes(1)
    expect(getTask).toHaveBeenCalledWith('aaaaaaaa-0000-0000-0000-000000000001')

    const rows = wrapper.findAll('[data-testid="diff-row"]')
    // Only the changed field: title and status are unchanged (the stored task has them).
    expect(rows).toHaveLength(1)
    expect(rows[0].attributes('data-field')).toBe('priority')
    expect(rows[0].find('[data-testid="diff-old"]').text()).toBe('medium')
    expect(rows[0].find('[data-testid="diff-old"]').classes()).toContain('line-through')
    expect(rows[0].find('[data-testid="diff-new"]').text()).toBe('high')
    expect(rows[0].text()).toContain('→')

    const sync = useSyncStore(pinia)
    expect(sync.isStale('tasks')).toBe(false)
    await wrapper.find('[data-testid="action-approve"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="action-applied"]').text()).toBe('Applied')
    expect(sync.isStale('tasks')).toBe(true)
    expect(sync.isStale('plan')).toBe(true)
  })

  it('shows the new values only with a note when the current task cannot be fetched', async () => {
    vi.mocked(getTask).mockRejectedValue(new ApiError('Not found.', { status: 404 }))
    vi.mocked(getConversation).mockResolvedValue(
      makeConversation({
        actions: [
          makeAction({
            toolName: 'update_task',
            arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001', priority: 'high' },
          }),
        ],
      }),
    )
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    expect(wrapper.find('[data-testid="diff-old"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="diff-new"]').text()).toBe('high')
    expect(wrapper.find('[data-testid="diff-unavailable"]').text()).toBe('Current values unavailable')
  })

  it('shows the server error code, never Applied, when the approval fails', async () => {
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ actions: [makeAction()] }))
    vi.mocked(approveAction).mockRejectedValue(
      new ApiError('The tool failed.', { status: 500, code: 'tool_execution_failed' }),
    )
    const { wrapper, pinia } = await mountAt(`/assistant/${conversationId}`)

    await wrapper.find('[data-testid="action-approve"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="action-applied"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="action-not-applied"]').text()).toBe(
      'Not applied: tool_execution_failed',
    )
    expect(useSyncStore(pinia).isStale('tasks')).toBe(false)
  })

  it('marks memory stale after an approved remember', async () => {
    const rememberAction = makeAction({
      toolName: 'remember',
      arguments: { category: 'preference', text: 'I prefer mornings' },
    })
    vi.mocked(getConversation).mockResolvedValue(makeConversation({ actions: [rememberAction] }))
    vi.mocked(approveAction).mockResolvedValue({
      ...rememberAction,
      status: 'approvedExecuted',
      result: { status: 'succeeded', actionId: actionId, message: 'Saved to memory.' },
    })
    const { wrapper, pinia } = await mountAt(`/assistant/${conversationId}`)

    expect(wrapper.find('[data-testid="remember-card"]').exists()).toBe(true)
    await wrapper.find('[data-testid="action-approve"]').trigger('click')
    await flushPromises()

    expect(useSyncStore(pinia).isStale('memory')).toBe(true)
  })

  // --- R-05: the composer and auto-scroll ------------------------------------
  function reply(): SendMessageResponse {
    return {
      userMessage: makeMessage({ id: 'u2', sequence: 2, content: 'Hi' }),
      assistantMessage: makeMessage({ id: 'a2', sequence: 3, role: 'assistant', content: 'Hello!' }),
      assistantMessages: [makeMessage({ id: 'a2', sequence: 3, role: 'assistant', content: 'Hello!' })],
      actions: [],
    }
  }

  it('disables Send on an empty or whitespace draft and while sending', async () => {
    let resolveSend: (value: SendMessageResponse) => void = () => {}
    vi.mocked(sendMessage).mockImplementation(() => new Promise((resolve) => (resolveSend = resolve)))
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)
    const send = () => wrapper.find('[data-testid="send-message"]')

    expect(send().attributes('disabled')).toBeDefined()
    await wrapper.find('[data-testid="message-input"]').setValue('   ')
    expect(send().attributes('disabled')).toBeDefined()

    await wrapper.find('[data-testid="message-input"]').setValue('Hi')
    expect(send().attributes('disabled')).toBeUndefined()
    expect(send().attributes('aria-label')).toBe('Send')

    await send().trigger('submit')
    await flushPromises()
    expect(send().attributes('disabled')).toBeDefined()
    expect(wrapper.find('[data-testid="message-input"]').attributes('disabled')).toBeDefined()

    resolveSend(reply())
    await flushPromises()
    expect(send().attributes('disabled')).toBeDefined()
  })

  it('shows the Thinking skeleton while the reply is pending, then the reply', async () => {
    let resolveSend: (value: SendMessageResponse) => void = () => {}
    vi.mocked(sendMessage).mockImplementation(() => new Promise((resolve) => (resolveSend = resolve)))
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    await wrapper.find('[data-testid="message-input"]').setValue('Hi')
    await wrapper.find('[data-testid="message-input"]').trigger('keydown', { key: 'Enter' })
    await flushPromises()

    expect(wrapper.find('[data-testid="thinking"]').text()).toContain('Thinking…')
    expect(wrapper.find('[data-testid="chat-message-assistant"]').exists()).toBe(false)

    resolveSend(reply())
    await flushPromises()

    expect(wrapper.find('[data-testid="thinking"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="chat-message-assistant"]').text()).toContain('Hello!')
  })

  it('keeps the text and shows the error when sending fails', async () => {
    vi.mocked(sendMessage).mockRejectedValue(
      new ApiError('AI assistant is unavailable.', { status: 503 }),
    )
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)

    await wrapper.find('[data-testid="message-input"]').setValue('Plan it')
    await wrapper.find('[data-testid="send-message"]').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="pending-message"]').text()).toContain('Plan it')
    expect(wrapper.find('[data-testid="message-error-summary"]').text()).toContain(
      'temporarily unavailable',
    )
  })

  it('scrolls to the newest message after sending and after the reply', async () => {
    let resolveSend: (value: SendMessageResponse) => void = () => {}
    vi.mocked(sendMessage).mockImplementation(() => new Promise((resolve) => (resolveSend = resolve)))
    const { wrapper } = await mountAt(`/assistant/${conversationId}`)
    const log = wrapper.find('[data-testid="message-log"]').element as HTMLElement
    const setter = vi.spyOn(log, 'scrollTop', 'set')
    // jsdom has no layout: a fixed scroll height shows what was assigned.
    Object.defineProperty(log, 'scrollHeight', { configurable: true, value: 500 })

    await wrapper.find('[data-testid="message-input"]').setValue('Hi')
    await wrapper.find('[data-testid="message-input"]').trigger('keydown', { key: 'Enter' })
    await flushPromises()
    const afterSend = setter.mock.calls.length
    expect(afterSend).toBeGreaterThan(0)
    expect(setter).toHaveBeenLastCalledWith(500)

    resolveSend(reply())
    await flushPromises()
    expect(setter.mock.calls.length).toBeGreaterThan(afterSend)
    expect(setter).toHaveBeenLastCalledWith(500)
  })
})
