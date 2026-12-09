import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { ApiError } from '../services/http'
import { toApiError } from './tasks'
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
  type AiProviderStatus,
  type AssistantAction,
  type Conversation,
  type ConversationSummary,
  type SendMessageResponse,
} from '../services/assistantApi'

/** The user's message while it is in flight or after it failed (kept visible with a retry). */
export interface PendingMessage {
  text: string
  /** Null while sending, the failure once the request failed. */
  error: ApiError | null
}

/** One decision per action in flight (`approve` or `reject`), keyed by action id. */
export type ActionDecision = 'approve' | 'reject'

/**
 * The assistant store: provider status, the conversation list, the open conversation (messages
 * and actions), the send state and the per-action decision state.
 *
 * A sent message is shown at once as a pending user bubble. On success the bubble is replaced by
 * the messages the server stored; on failure it stays with the problem details, so the text is
 * never lost and can be retried. Action cards always come from the recorded actions, never from
 * the assistant's text (D-008).
 */
export const useAssistantStore = defineStore('assistant', () => {
  const status = ref<AiProviderStatus | null>(null)
  const statusLoading = ref(false)
  const statusError = ref<ApiError | null>(null)

  const conversations = ref<ConversationSummary[]>([])
  const conversationsLoading = ref(false)
  const conversationsError = ref<ApiError | null>(null)
  const conversationsLoaded = ref(false)

  const current = ref<Conversation | null>(null)
  const currentLoading = ref(false)
  const currentError = ref<ApiError | null>(null)

  const sending = ref(false)
  const pendingMessage = ref<PendingMessage | null>(null)

  /** Decision in flight per action id, so both buttons are disabled while one runs. */
  const deciding = ref<Record<string, ActionDecision | undefined>>({})
  /** Transport/decision errors per action id (the action's own errors are in the action). */
  const actionErrors = ref<Record<string, string[] | undefined>>({})
  /**
   * The server's problem code of a failed decision per action id (`tool_execution_failed`, or
   * `HTTP 500` when the answer carried no code): the card shows it, never "Applied".
   */
  const actionErrorCodes = ref<Record<string, string | undefined>>({})
  /** Notes per action id, e.g. after a 409 ("already decided"). */
  const actionNotices = ref<Record<string, string | undefined>>({})

  let conversationSequence = 0

  /** The input stays usable until the status endpoint actually says it is not configured. */
  const isConfigured = computed(() => status.value?.configured !== false)

  const hasPendingAction = computed(
    () => current.value?.actions.some((action) => action.status === 'pendingApproval') ?? false,
  )

  function isDeciding(actionId: string): boolean {
    return deciding.value[actionId] !== undefined
  }

  async function loadStatus(): Promise<void> {
    statusLoading.value = true
    statusError.value = null
    try {
      status.value = await getAssistantStatus()
    } catch (caught) {
      statusError.value = toApiError(caught)
    } finally {
      statusLoading.value = false
    }
  }

  /** Loads the list, newest first (the server already sorts by last change). */
  async function loadConversations(): Promise<void> {
    conversationsLoading.value = true
    conversationsError.value = null
    try {
      conversations.value = await listConversations()
      conversationsLoaded.value = true
    } catch (caught) {
      conversationsError.value = toApiError(caught)
    } finally {
      conversationsLoading.value = false
    }
  }

  /** Loads one conversation (deep link / reload). A stale answer never replaces a newer one. */
  async function openConversation(id: string): Promise<void> {
    const sequence = ++conversationSequence
    currentLoading.value = true
    currentError.value = null
    pendingMessage.value = null
    try {
      const conversation = await getConversation(id)
      if (sequence !== conversationSequence) {
        return
      }
      current.value = conversation
      upsertSummary(conversation)
    } catch (caught) {
      if (sequence !== conversationSequence) {
        return
      }
      current.value = null
      currentError.value = toApiError(caught)
    } finally {
      if (sequence === conversationSequence) {
        currentLoading.value = false
      }
    }
  }

  /** Creates an empty conversation and opens it; returns its id for the route. */
  async function startConversation(): Promise<string> {
    const created = await createConversation()
    upsertSummary(created)
    conversationSequence++
    current.value = created
    currentError.value = null
    pendingMessage.value = null
    return created.id
  }

  async function removeConversation(id: string): Promise<void> {
    await deleteConversation(id)
    conversations.value = conversations.value.filter((item) => item.id !== id)
    if (current.value?.id === id) {
      conversationSequence++
      current.value = null
    }
  }

  /** Sends the pending text again (the Retry button of a failed message). */
  async function retry(): Promise<void> {
    if (pendingMessage.value) {
      await send(pendingMessage.value.text)
    }
  }

  /**
   * Sends one user message. The text is shown at once; on success the stored messages and
   * actions replace it, on failure it stays with the problem details.
   */
  async function send(text: string): Promise<void> {
    const content = text.trim()
    if (content === '' || sending.value || !current.value) {
      return
    }

    const conversationId = current.value.id
    sending.value = true
    pendingMessage.value = { text: content, error: null }

    try {
      const response = await sendMessage(conversationId, content)
      if (current.value?.id !== conversationId) {
        // The user switched conversations meanwhile: the turn is stored, the list is not.
        return
      }
      applyTurn(response)
      pendingMessage.value = null
      void refreshSummaries()
    } catch (caught) {
      if (current.value?.id === conversationId) {
        pendingMessage.value = { text: content, error: toApiError(caught) }
      }
    } finally {
      sending.value = false
    }
  }

  /** Approves a pending action; the server executes the stored arguments exactly once. */
  async function approve(actionId: string): Promise<void> {
    await decide(actionId, 'approve')
  }

  /** Rejects a pending action; nothing is executed. */
  async function reject(actionId: string): Promise<void> {
    await decide(actionId, 'reject')
  }

  async function decide(actionId: string, decision: ActionDecision): Promise<void> {
    if (isDeciding(actionId)) {
      return
    }

    const known = findAction(actionId)
    deciding.value = { ...deciding.value, [actionId]: decision }
    clearActionMessages(actionId)

    try {
      const updated = decision === 'approve' ? await approveAction(actionId) : await rejectAction(actionId)
      replaceAction(updated)
    } catch (caught) {
      const error = toApiError(caught)
      if (error.status === 409) {
        // The action was decided elsewhere (another tab, a double click): reload its state.
        actionNotices.value = {
          ...actionNotices.value,
          [actionId]: 'This action was already decided.',
        }
        await reloadActions(known?.conversationId ?? current.value?.id)
      } else {
        actionErrors.value = { ...actionErrors.value, [actionId]: describeError(error) }
        actionErrorCodes.value = {
          ...actionErrorCodes.value,
          [actionId]: error.code ?? (error.status > 0 ? `HTTP ${error.status}` : 'network_error'),
        }
      }
    } finally {
      const { [actionId]: _done, ...rest } = deciding.value
      deciding.value = rest
    }
  }

  /** Replaces all actions of a conversation with the server's current ones. */
  async function reloadActions(conversationId: string | undefined): Promise<void> {
    if (!conversationId) {
      return
    }
    try {
      const actions = await listActions(conversationId)
      if (current.value?.id === conversationId) {
        current.value = { ...current.value, actions }
      }
    } catch {
      // The 409 note already says what happened; a failed reload must not throw at the user.
    }
  }

  function applyTurn(response: SendMessageResponse): void {
    if (!current.value) {
      return
    }

    const messages = [...current.value.messages]
    for (const message of [response.userMessage, ...response.assistantMessages]) {
      if (!messages.some((existing) => existing.id === message.id)) {
        messages.push(message)
      }
    }

    const actions = [...current.value.actions]
    for (const action of response.actions) {
      const index = actions.findIndex((existing) => existing.id === action.id)
      if (index >= 0) {
        actions[index] = action
      } else {
        actions.push(action)
      }
    }

    current.value = { ...current.value, messages, actions }
  }

  function replaceAction(updated: AssistantAction): void {
    if (!current.value) {
      return
    }
    current.value = {
      ...current.value,
      actions: current.value.actions.map((action) => (action.id === updated.id ? updated : action)),
    }
  }

  function findAction(actionId: string): AssistantAction | undefined {
    return current.value?.actions.find((action) => action.id === actionId)
  }

  function clearActionMessages(actionId: string): void {
    const { [actionId]: _error, ...errors } = actionErrors.value
    actionErrors.value = errors
    const { [actionId]: _code, ...codes } = actionErrorCodes.value
    actionErrorCodes.value = codes
    const { [actionId]: _notice, ...notices } = actionNotices.value
    actionNotices.value = notices
  }

  /** Inserts or refreshes a list item and keeps the list newest first. */
  function upsertSummary(conversation: { id: string; title: string; createdAtUtc: string; updatedAtUtc: string }): void {
    const summary: ConversationSummary = {
      id: conversation.id,
      title: conversation.title,
      createdAtUtc: conversation.createdAtUtc,
      updatedAtUtc: conversation.updatedAtUtc,
    }
    conversations.value = [summary, ...conversations.value.filter((item) => item.id !== summary.id)].sort(
      (left, right) => right.updatedAtUtc.localeCompare(left.updatedAtUtc),
    )
  }

  /**
   * A silent list refresh after a turn (titles and order change); failures are ignored. The open
   * conversation takes its title from the same answer, because the first message names it.
   */
  async function refreshSummaries(): Promise<void> {
    try {
      const summaries = await listConversations()
      conversations.value = summaries

      const open = current.value
      const summary = open ? summaries.find((item) => item.id === open.id) : undefined
      if (open && summary) {
        current.value = { ...open, title: summary.title, updatedAtUtc: summary.updatedAtUtc }
      }
    } catch {
      // The chat already has its answer; a stale list is better than an error banner.
    }
  }

  /** Forgets the open conversation (the list and status stay). */
  function clearCurrent(): void {
    conversationSequence++
    current.value = null
    currentError.value = null
    pendingMessage.value = null
    deciding.value = {}
    actionErrors.value = {}
    actionErrorCodes.value = {}
    actionNotices.value = {}
  }

  return {
    status,
    statusLoading,
    statusError,
    conversations,
    conversationsLoading,
    conversationsError,
    conversationsLoaded,
    current,
    currentLoading,
    currentError,
    sending,
    pendingMessage,
    deciding,
    actionErrors,
    actionErrorCodes,
    actionNotices,
    isConfigured,
    hasPendingAction,
    isDeciding,
    loadStatus,
    loadConversations,
    openConversation,
    startConversation,
    removeConversation,
    send,
    retry,
    approve,
    reject,
    clearCurrent,
  }
})

/**
 * The user-facing lines of an API failure: the problem details title/detail plus every field
 * error, with a concrete hint for the two provider statuses.
 */
export function describeError(error: ApiError): string[] {
  const lines: string[] = []

  if (error.status === 503) {
    lines.push('The assistant is temporarily unavailable. Your message was not sent; try again in a moment.')
  } else if (error.status === 502) {
    lines.push('The AI service rejected the request. Check the API key and the model configuration.')
  } else if (error.status === 400) {
    lines.push('The message was rejected.')
  } else if (error.status === 404) {
    lines.push('This conversation no longer exists.')
  } else if (error.status === 0) {
    lines.push('Cannot reach the API. Check that the server is running.')
  } else if (error.status === 409) {
    lines.push('This action was already decided.')
  }

  if (error.title && !lines.includes(error.title)) {
    lines.push(error.title)
  }
  if (error.detail && !lines.includes(error.detail) && error.detail !== error.title) {
    lines.push(error.detail)
  }

  for (const [field, messages] of Object.entries(error.errors)) {
    for (const message of messages) {
      lines.push(field === 'body' ? message : `${field}: ${message}`)
    }
  }

  return lines.length > 0 ? lines : [error.message]
}
