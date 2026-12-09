import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { ApiError, type FieldErrors } from '../services/http'
import { toApiError } from './tasks'
import {
  getStatus as getGoogleStatus,
  startConnect,
  disconnect as disconnectGoogle,
  type GoogleStatus,
} from '../services/googleApi'
import {
  acceptActionItem,
  approveDraft as approveDraftRequest,
  getDraft,
  getMessage,
  getMessageSummary,
  getThread,
  getThreadSummary,
  listDrafts,
  listMessages,
  proposeActionItems,
  rejectDraft as rejectDraftRequest,
  suggestReplyDraft,
  summarizeMessage,
  summarizeThread,
  updateDraft,
  type ActionItemDto,
  type EmailDraftDecisionResponse,
  type EmailDraftResponse,
  type EmailDraftStatus,
  type EmailSummaryResponse,
  type GmailListItem,
  type GmailMessageDetail,
  type GmailThread,
  type GmailThreadResponse,
  type UpdateEmailDraftRequest,
} from '../services/gmailApi'
import type { Task } from '../services/tasksApi'

/** The label switch of the inbox list. */
export type EmailLabel = 'INBOX' | 'SENT'

/** The two summary kinds the detail view can ask for. */
export type SummaryKind = 'message' | 'thread'

/** One draft decision's visible outcome (the server's honest message, never invented). */
export interface DraftDecisionState {
  response: EmailDraftDecisionResponse | null
  error: ApiError | null
}

/** The state of one action-item card (by position in the proposal list). */
export interface ActionItemCardState {
  /** The created task, once accepted (the card is then disabled). */
  task: Task | null
  /** True while its accept request runs. */
  accepting: boolean
  /** The server field errors of a 400 (all at once). */
  fieldErrors: FieldErrors
  /** Other failures (409, network...), one line each. */
  errors: string[]
}

/**
 * The email store: the Google connection status, the inbox list, the open message (with its
 * thread), the message/thread summaries, the action-item proposals and the local drafts.
 *
 * Every operation has its own loading flag and error, so a slow summary never blocks the list.
 * The server's answers are the only truth: an approve that did not return status `created` never
 * marks the draft created, and the decision message is stored exactly as the server sent it.
 */
export const useEmailStore = defineStore('email', () => {
  // --- Google connection ----------------------------------------------------
  const googleStatus = ref<GoogleStatus | null>(null)
  const googleLoading = ref(false)
  const googleError = ref<ApiError | null>(null)
  const googleStarting = ref(false)
  const googleDisconnecting = ref(false)

  // --- Inbox list -----------------------------------------------------------
  const items = ref<GmailListItem[]>([])
  const nextPageToken = ref<string | null>(null)
  const mode = ref<'fake' | 'live' | null>(null)
  const query = ref('')
  const label = ref<EmailLabel>('INBOX')
  const loading = ref(false)
  const loadingMore = ref(false)
  const error = ref<ApiError | null>(null)
  const loaded = ref(false)

  let listSequence = 0

  // --- Open message and thread ---------------------------------------------
  const selected = ref<GmailMessageDetail | null>(null)
  const thread = ref<GmailThread | null>(null)
  const messageLoading = ref(false)
  const threadLoading = ref(false)
  const messageError = ref<ApiError | null>(null)
  const threadError = ref<ApiError | null>(null)

  let messageSequence = 0

  // --- Summaries (never block the rest) ------------------------------------
  const summaries = ref<Record<SummaryKind, EmailSummaryResponse | null>>({
    message: null,
    thread: null,
  })
  const summaryLoading = ref<Record<SummaryKind, boolean>>({ message: false, thread: false })
  const summaryError = ref<Record<SummaryKind, ApiError | null>>({ message: null, thread: null })

  // --- Action-item proposals ----------------------------------------------
  const proposals = ref<ActionItemDto[]>([])
  const proposalsLoading = ref(false)
  const proposalsError = ref<ApiError | null>(null)
  const cardStates = ref<ActionItemCardState[]>([])
  /** The message id the proposals belong to (the accept request needs it). */
  const proposalsMessageId = ref<string | null>(null)

  // --- Drafts --------------------------------------------------------------
  const drafts = ref<EmailDraftResponse[]>([])
  const draftsLoading = ref(false)
  const draftsError = ref<ApiError | null>(null)

  const currentDraft = ref<EmailDraftResponse | null>(null)
  const draftLoading = ref(false)
  const draftError = ref<ApiError | null>(null)
  const draftSaving = ref(false)
  const draftFieldErrors = ref<FieldErrors>({})
  /** Failures that are not field errors (no `errors` in the problem details), one line each. */
  const draftOtherErrors = ref<string[]>([])
  const draftRejecting = ref(false)
  const draftApproving = ref(false)
  /** The last approve/reject answer (or its failure). */
  const draftDecision = ref<DraftDecisionState | null>(null)

  let draftSequence = 0

  // --- Derived -------------------------------------------------------------
  const isFake = computed(() => mode.value === 'fake' || googleStatus.value?.mode === 'fake')
  const needsReconnect = computed(
    () => googleStatus.value?.status === 'reconnectNeeded',
  )
  const isGoogleConnected = computed(() => googleStatus.value?.connected === true)
  /** True when a live list cannot work: not connected, or a reconnect is required. */
  const needsGoogle = computed(
    () => googleStatus.value !== null && googleStatus.value.mode === 'live' && !isGoogleConnected.value,
  )
  const hasMore = computed(() => nextPageToken.value !== null)
  const draftIsProposed = computed(() => currentDraft.value?.status === 'proposed')

  // --- Google actions ------------------------------------------------------
  async function loadGoogleStatus(): Promise<void> {
    googleLoading.value = true
    googleError.value = null
    try {
      googleStatus.value = await getGoogleStatus()
    } catch (caught) {
      googleError.value = toApiError(caught)
    } finally {
      googleLoading.value = false
    }
  }

  /** Starts the consent flow; returns the URL to open (null when it failed). */
  async function startGoogleConnect(): Promise<string | null> {
    googleStarting.value = true
    googleError.value = null
    try {
      const start = await startConnect()
      return start.authorizationUrl
    } catch (caught) {
      googleError.value = toApiError(caught)
      return null
    } finally {
      googleStarting.value = false
    }
  }

  async function disconnectGoogleAccount(): Promise<void> {
    googleDisconnecting.value = true
    googleError.value = null
    try {
      await disconnectGoogle()
      googleStatus.value = null
      items.value = []
      loaded.value = false
      await loadGoogleStatus()
    } catch (caught) {
      googleError.value = toApiError(caught)
    } finally {
      googleDisconnecting.value = false
    }
  }

  // --- Inbox ---------------------------------------------------------------
  /** Loads page one for a query and label (the current ones when omitted). */
  async function loadMessages(
    next: { q?: string; label?: EmailLabel } = {},
  ): Promise<void> {
    const sequence = ++listSequence
    if (next.q !== undefined) query.value = next.q
    if (next.label !== undefined) label.value = next.label
    loading.value = true
    error.value = null
    try {
      const response = await listMessages({ q: query.value, label: label.value })
      if (sequence !== listSequence) {
        return
      }
      items.value = response.items
      nextPageToken.value = response.nextPageToken
      mode.value = response.mode
      loaded.value = true
    } catch (caught) {
      if (sequence !== listSequence) {
        return
      }
      error.value = toApiError(caught)
    } finally {
      if (sequence === listSequence) {
        loading.value = false
      }
    }
  }

  /** Appends the next page (the same query and label). */
  async function loadMore(): Promise<void> {
    if (!nextPageToken.value || loading.value || loadingMore.value) {
      return
    }
    const sequence = listSequence
    const token = nextPageToken.value
    loadingMore.value = true
    error.value = null
    try {
      const response = await listMessages({ q: query.value, label: label.value, pageToken: token })
      if (sequence !== listSequence) {
        return
      }
      items.value = [...items.value, ...response.items]
      nextPageToken.value = response.nextPageToken
      mode.value = response.mode
    } catch (caught) {
      if (sequence === listSequence) {
        error.value = toApiError(caught)
      }
    } finally {
      loadingMore.value = false
    }
  }

  async function search(q: string): Promise<void> {
    await loadMessages({ q: q.trim() })
  }

  async function setLabel(next: EmailLabel): Promise<void> {
    await loadMessages({ label: next })
  }

  // --- Open message --------------------------------------------------------
  /** Loads one message and then its thread (a thread failure stays separate). */
  async function openMessage(id: string): Promise<void> {
    const sequence = ++messageSequence
    messageLoading.value = true
    messageError.value = null
    threadError.value = null
    selected.value = null
    thread.value = null
    summaries.value = { message: null, thread: null }
    summaryError.value = { message: null, thread: null }
    proposals.value = []
    proposalsError.value = null
    cardStates.value = []
    proposalsMessageId.value = null

    try {
      const response = await getMessage(id)
      if (sequence !== messageSequence) {
        return
      }
      selected.value = response.item
      mode.value = response.mode
      await loadThread(response.item.threadId, sequence)
      await loadStoredSummaries(response.item, sequence)
    } catch (caught) {
      if (sequence !== messageSequence) {
        return
      }
      messageError.value = toApiError(caught)
    } finally {
      if (sequence === messageSequence) {
        messageLoading.value = false
      }
    }
  }

  async function loadThread(threadId: string, sequence = messageSequence): Promise<void> {
    threadLoading.value = true
    threadError.value = null
    try {
      const response: GmailThreadResponse = await getThread(threadId)
      if (sequence !== messageSequence) {
        return
      }
      thread.value = response.item
    } catch (caught) {
      if (sequence === messageSequence) {
        threadError.value = toApiError(caught)
      }
    } finally {
      if (sequence === messageSequence) {
        threadLoading.value = false
      }
    }
  }

  /** Shows a stored summary when the GET returns one (a 404 is simply "none yet"). */
  async function loadStoredSummaries(
    message: GmailMessageDetail,
    sequence = messageSequence,
  ): Promise<void> {
    const [messageSummary, threadSummary] = await Promise.all([
      getMessageSummary(message.id).catch(() => null),
      getThreadSummary(message.threadId).catch(() => null),
    ])
    if (sequence !== messageSequence) {
      return
    }
    summaries.value = { message: messageSummary, thread: threadSummary }
  }

  /** Runs one of the three AI jobs for the open message or thread (explicit click only). */
  async function summarize(kind: SummaryKind): Promise<void> {
    const message = selected.value
    if (!message || summaryLoading.value[kind]) {
      return
    }
    summaryLoading.value = { ...summaryLoading.value, [kind]: true }
    summaryError.value = { ...summaryError.value, [kind]: null }
    try {
      const result =
        kind === 'message'
          ? await summarizeMessage(message.id)
          : await summarizeThread(message.threadId)
      summaries.value = { ...summaries.value, [kind]: result }
    } catch (caught) {
      summaryError.value = { ...summaryError.value, [kind]: toApiError(caught) }
    } finally {
      summaryLoading.value = { ...summaryLoading.value, [kind]: false }
    }
  }

  // --- Action items --------------------------------------------------------
  /** Proposes action items of the open message; a 502 clears the cards. */
  async function findActionItems(): Promise<void> {
    const message = selected.value
    if (!message || proposalsLoading.value) {
      return
    }
    proposalsLoading.value = true
    proposalsError.value = null
    try {
      const response = await proposeActionItems(message.id)
      proposals.value = response.items
      proposalsMessageId.value = message.id
      mode.value = response.mode
      cardStates.value = response.items.map(() => ({
        task: null,
        accepting: false,
        fieldErrors: {},
        errors: [],
      }))
    } catch (caught) {
      proposals.value = []
      cardStates.value = []
      proposalsMessageId.value = null
      proposalsError.value = toApiError(caught)
    } finally {
      proposalsLoading.value = false
    }
  }

  /** Accepts one proposal exactly once (the card is disabled afterwards). */
  async function acceptCard(
    index: number,
    input: { title: string; dueDate?: string | null; notes?: string | null },
  ): Promise<void> {
    const state = cardStates.value[index]
    const messageId = proposalsMessageId.value
    if (!state || state.task || state.accepting || !messageId) {
      return
    }

    cardStates.value = cardStates.value.map((card, position) =>
      position === index ? { ...card, accepting: true, fieldErrors: {}, errors: [] } : card,
    )

    try {
      const task = await acceptActionItem({
        title: input.title,
        dueDate: input.dueDate ?? null,
        notes: input.notes ?? null,
        sourceMessageId: messageId,
      })
      cardStates.value = cardStates.value.map((card, position) =>
        position === index ? { ...card, task, accepting: false } : card,
      )
    } catch (caught) {
      const apiError = toApiError(caught)
      cardStates.value = cardStates.value.map((card, position) =>
        position === index
          ? {
              ...card,
              accepting: false,
              fieldErrors: apiError.errors,
              errors: Object.keys(apiError.errors).length === 0 ? [apiError.message] : [],
            }
          : card,
      )
    }
  }

  // --- Drafts --------------------------------------------------------------
  async function loadDrafts(status: EmailDraftStatus | null = null): Promise<void> {
    draftsLoading.value = true
    draftsError.value = null
    try {
      drafts.value = await listDrafts(status)
    } catch (caught) {
      draftsError.value = toApiError(caught)
    } finally {
      draftsLoading.value = false
    }
  }

  async function openDraft(id: string): Promise<void> {
    const sequence = ++draftSequence
    draftLoading.value = true
    draftError.value = null
    draftFieldErrors.value = {}
    draftOtherErrors.value = []
    draftDecision.value = null
    try {
      const draft = await getDraft(id)
      if (sequence !== draftSequence) {
        return
      }
      currentDraft.value = draft
      upsertDraft(draft)
    } catch (caught) {
      if (sequence !== draftSequence) {
        return
      }
      currentDraft.value = null
      draftError.value = toApiError(caught)
    } finally {
      if (sequence === draftSequence) {
        draftLoading.value = false
      }
    }
  }

  /** Asks the AI for a reply draft and opens it (it is only stored locally). */
  async function createReplyDraft(messageId: string): Promise<EmailDraftResponse | null> {
    draftError.value = null
    draftFieldErrors.value = {}
    draftOtherErrors.value = []
    draftDecision.value = null
    try {
      const draft = await suggestReplyDraft(messageId)
      draftSequence++
      currentDraft.value = draft
      upsertDraft(draft)
      return draft
    } catch (caught) {
      draftError.value = toApiError(caught)
      return null
    }
  }

  /** Saves an edit of a proposed draft; a 400 keeps every field error. */
  async function saveDraft(input: UpdateEmailDraftRequest): Promise<void> {
    const draft = currentDraft.value
    if (!draft || draftSaving.value) {
      return
    }
    draftSaving.value = true
    draftFieldErrors.value = {}
    draftOtherErrors.value = []
    try {
      const updated = await updateDraft(draft.id, input)
      currentDraft.value = updated
      upsertDraft(updated)
    } catch (caught) {
      const apiError = toApiError(caught)
      // Every field error is kept, `body` included: for a draft, `body` is also a real field.
      draftFieldErrors.value = apiError.errors
      draftOtherErrors.value =
        Object.keys(apiError.errors).length === 0 ? [apiError.message] : []
    } finally {
      draftSaving.value = false
    }
  }

  /**
   * The one Gmail write, only after the confirm step. The draft becomes `created` only when the
   * server says so; a failed decision (or a 409/5xx) leaves it as it was and keeps the error.
   */
  async function approveCurrentDraft(): Promise<void> {
    const draft = currentDraft.value
    if (!draft || draftApproving.value) {
      return
    }
    draftApproving.value = true
    try {
      const response = await approveDraftRequest(draft.id)
      draftDecision.value = { response, error: null }
      // The server's status is applied, never assumed: `failed` stays failed.
      applyDraftStatus(response.status)
    } catch (caught) {
      const apiError = toApiError(caught)
      if (apiError.status === 409) {
        // Already decided elsewhere: reload the stored state instead of guessing it.
        await openDraft(draft.id)
      }
      // Set after the reload, which clears it.
      draftDecision.value = { response: null, error: apiError }
    } finally {
      draftApproving.value = false
    }
  }

  async function rejectCurrentDraft(): Promise<void> {
    const draft = currentDraft.value
    if (!draft || draftRejecting.value) {
      return
    }
    draftRejecting.value = true
    try {
      const response = await rejectDraftRequest(draft.id)
      draftDecision.value = { response, error: null }
      applyDraftStatus(response.status)
    } catch (caught) {
      const apiError = toApiError(caught)
      draftDecision.value = { response: null, error: apiError }
    } finally {
      draftRejecting.value = false
    }
  }

  /** Applies the status the server returned to the open draft and the list. */
  function applyDraftStatus(status: EmailDraftStatus): void {
    if (currentDraft.value) {
      const updated = { ...currentDraft.value, status }
      currentDraft.value = updated
      upsertDraft(updated)
    }
  }

  function upsertDraft(draft: EmailDraftResponse): void {
    const exists = drafts.value.some((item) => item.id === draft.id)
    drafts.value = exists
      ? drafts.value.map((item) => (item.id === draft.id ? draft : item))
      : [draft, ...drafts.value]
  }

  return {
    googleStatus,
    googleLoading,
    googleError,
    googleStarting,
    googleDisconnecting,
    items,
    nextPageToken,
    mode,
    query,
    label,
    loading,
    loadingMore,
    error,
    loaded,
    selected,
    thread,
    messageLoading,
    threadLoading,
    messageError,
    threadError,
    summaries,
    summaryLoading,
    summaryError,
    proposals,
    proposalsLoading,
    proposalsError,
    cardStates,
    proposalsMessageId,
    drafts,
    draftsLoading,
    draftsError,
    currentDraft,
    draftLoading,
    draftError,
    draftSaving,
    draftFieldErrors,
    draftOtherErrors,
    draftRejecting,
    draftApproving,
    draftDecision,
    isFake,
    needsReconnect,
    isGoogleConnected,
    needsGoogle,
    hasMore,
    draftIsProposed,
    loadGoogleStatus,
    startGoogleConnect,
    disconnectGoogleAccount,
    loadMessages,
    loadMore,
    search,
    setLabel,
    openMessage,
    summarize,
    findActionItems,
    acceptCard,
    loadDrafts,
    openDraft,
    createReplyDraft,
    saveDraft,
    approveCurrentDraft,
    rejectCurrentDraft,
  }
})
