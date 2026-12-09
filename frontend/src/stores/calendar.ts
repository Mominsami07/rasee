import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { ApiError, type FieldErrors } from '../services/http'
import { toApiError } from './tasks'
import {
  approveProposal,
  createProposal,
  getDay,
  getEvent,
  getProposal,
  getWeek,
  listProposals,
  rejectProposal,
  updateProposal,
  type CalendarEventDetail,
  type CalendarProposalDecisionResponse,
  type CalendarProposalInput,
  type CalendarProposalResponse,
  type CalendarProposalStatus,
  type CalendarViewResponse,
} from '../services/calendarApi'

/** The two views of `/calendar`. */
export type CalendarViewMode = 'day' | 'week'

/** One proposal decision's visible outcome (the server's honest message, never invented). */
export interface ProposalDecisionState {
  response: CalendarProposalDecisionResponse | null
  error: ApiError | null
}

/**
 * The calendar store: the day/week view, one open event, the proposal list and the open
 * proposal (with its approval).
 *
 * Every operation has its own loading flag and error, so a slow detail never blocks the view.
 * The server's answers are the only truth: an approve that did not return status `created`
 * never marks the proposal created, and the decision message is kept exactly as it was sent.
 */
export const useCalendarStore = defineStore('calendar', () => {
  // --- Day / week view ------------------------------------------------------
  const viewMode = ref<CalendarViewMode>('day')
  /** The date (day) or Monday (week) last requested; null means "today / this week". */
  const viewDate = ref<string | null>(null)
  const dayView = ref<CalendarViewResponse | null>(null)
  const weekView = ref<CalendarViewResponse | null>(null)
  const viewLoading = ref(false)
  const viewError = ref<ApiError | null>(null)
  /** The mode and the IANA zone of the last loaded window (kept while the next one loads). */
  const mode = ref<'fake' | 'live' | null>(null)
  const timeZone = ref<string | null>(null)

  let viewSequence = 0

  // --- One event ------------------------------------------------------------
  const selectedEvent = ref<CalendarEventDetail | null>(null)
  const eventMode = ref<'fake' | 'live' | null>(null)
  const eventLoading = ref(false)
  const eventError = ref<ApiError | null>(null)

  let eventSequence = 0

  // --- Proposal list --------------------------------------------------------
  const proposals = ref<CalendarProposalResponse[]>([])
  const proposalsStatus = ref<CalendarProposalStatus | null>(null)
  const proposalsLoading = ref(false)
  const proposalsError = ref<ApiError | null>(null)

  // --- One proposal (the editor) --------------------------------------------
  const currentProposal = ref<CalendarProposalResponse | null>(null)
  const proposalLoading = ref(false)
  const proposalError = ref<ApiError | null>(null)
  const proposalSaving = ref(false)
  const proposalFieldErrors = ref<FieldErrors>({})
  /** Failures that are not field errors (a 409, a network error...), one line each. */
  const proposalOtherErrors = ref<string[]>([])
  const proposalRejecting = ref(false)
  const proposalApproving = ref(false)
  /** The last approve/reject answer (or its failure). */
  const proposalDecision = ref<ProposalDecisionState | null>(null)

  let proposalSequence = 0

  // --- Creating a proposal --------------------------------------------------
  const creating = ref(false)
  const createError = ref<ApiError | null>(null)
  const createFieldErrors = ref<FieldErrors>({})
  const createdProposal = ref<CalendarProposalResponse | null>(null)

  // --- Derived --------------------------------------------------------------
  const currentView = computed(() =>
    viewMode.value === 'week' ? weekView.value : dayView.value,
  )
  const isFake = computed(() => mode.value === 'fake')
  const proposalIsProposed = computed(() => currentProposal.value?.status === 'proposed')

  // --- View actions ---------------------------------------------------------
  /** Loads one day (the date in `yyyy-MM-dd`, null for today in the calendar's zone). */
  async function loadDay(date: string | null = viewDate.value): Promise<void> {
    const sequence = ++viewSequence
    viewMode.value = 'day'
    viewDate.value = date
    viewLoading.value = true
    viewError.value = null
    try {
      const response = await getDay(date)
      if (sequence !== viewSequence) {
        return
      }
      dayView.value = response
      mode.value = response.mode
      timeZone.value = response.timeZone
    } catch (caught) {
      if (sequence === viewSequence) {
        viewError.value = toApiError(caught)
      }
    } finally {
      if (sequence === viewSequence) {
        viewLoading.value = false
      }
    }
  }

  /** Loads one week from its Monday (null for this week). */
  async function loadWeek(start: string | null = viewDate.value): Promise<void> {
    const sequence = ++viewSequence
    viewMode.value = 'week'
    viewDate.value = start
    viewLoading.value = true
    viewError.value = null
    try {
      const response = await getWeek(start)
      if (sequence !== viewSequence) {
        return
      }
      weekView.value = response
      mode.value = response.mode
      timeZone.value = response.timeZone
    } catch (caught) {
      if (sequence === viewSequence) {
        viewError.value = toApiError(caught)
      }
    } finally {
      if (sequence === viewSequence) {
        viewLoading.value = false
      }
    }
  }

  /** Loads the view of the URL (`day` or `week` with its date). */
  async function loadView(mode: CalendarViewMode, date: string | null): Promise<void> {
    if (mode === 'week') {
      await loadWeek(date)
    } else {
      await loadDay(date)
    }
  }

  /** Loads the view again with the last requested window (the Retry button). */
  async function reloadView(): Promise<void> {
    await loadView(viewMode.value, viewDate.value)
  }

  // --- Event actions --------------------------------------------------------
  async function openEvent(id: string): Promise<void> {
    const sequence = ++eventSequence
    eventLoading.value = true
    eventError.value = null
    selectedEvent.value = null
    try {
      const response = await getEvent(id)
      if (sequence !== eventSequence) {
        return
      }
      selectedEvent.value = response.item
      eventMode.value = response.mode
    } catch (caught) {
      if (sequence === eventSequence) {
        eventError.value = toApiError(caught)
      }
    } finally {
      if (sequence === eventSequence) {
        eventLoading.value = false
      }
    }
  }

  // --- Proposal list --------------------------------------------------------
  async function loadProposals(status: CalendarProposalStatus | null = proposalsStatus.value): Promise<void> {
    proposalsStatus.value = status
    proposalsLoading.value = true
    proposalsError.value = null
    try {
      proposals.value = await listProposals(status)
    } catch (caught) {
      proposalsError.value = toApiError(caught)
    } finally {
      proposalsLoading.value = false
    }
  }

  // --- One proposal ---------------------------------------------------------
  async function openProposal(id: string): Promise<void> {
    const sequence = ++proposalSequence
    proposalLoading.value = true
    proposalError.value = null
    proposalFieldErrors.value = {}
    proposalOtherErrors.value = []
    proposalDecision.value = null
    try {
      const proposal = await getProposal(id)
      if (sequence !== proposalSequence) {
        return
      }
      currentProposal.value = proposal
      upsertProposal(proposal)
    } catch (caught) {
      if (sequence !== proposalSequence) {
        return
      }
      currentProposal.value = null
      proposalError.value = toApiError(caught)
    } finally {
      if (sequence === proposalSequence) {
        proposalLoading.value = false
      }
    }
  }

  /** Stores a new proposal (nothing reaches Google); a 400 keeps every field error. */
  async function createNewProposal(
    input: CalendarProposalInput,
  ): Promise<CalendarProposalResponse | null> {
    if (creating.value) {
      return null
    }
    creating.value = true
    createError.value = null
    createFieldErrors.value = {}
    createdProposal.value = null
    try {
      const proposal = await createProposal(input)
      createdProposal.value = proposal
      upsertProposal(proposal)
      return proposal
    } catch (caught) {
      const apiError = toApiError(caught)
      createError.value = apiError
      createFieldErrors.value = apiError.errors
      return null
    } finally {
      creating.value = false
    }
  }

  /** Saves an edit of a proposed event; a 400 keeps every field error. */
  async function saveProposal(input: CalendarProposalInput): Promise<void> {
    const proposal = currentProposal.value
    if (!proposal || proposalSaving.value) {
      return
    }
    proposalSaving.value = true
    proposalFieldErrors.value = {}
    proposalOtherErrors.value = []
    try {
      const updated = await updateProposal(proposal.id, input)
      currentProposal.value = updated
      upsertProposal(updated)
    } catch (caught) {
      const apiError = toApiError(caught)
      proposalFieldErrors.value = apiError.errors
      proposalOtherErrors.value =
        Object.keys(apiError.errors).length === 0 ? [apiError.message] : []
    } finally {
      proposalSaving.value = false
    }
  }

  /**
   * The one Google write, only after the confirm step. The proposal becomes `created` only
   * when the server says so; a failed decision (or a 409/5xx) never marks it created.
   */
  async function approveCurrentProposal(): Promise<void> {
    const proposal = currentProposal.value
    if (!proposal || proposalApproving.value) {
      return
    }
    proposalApproving.value = true
    try {
      const response = await approveProposal(proposal.id)
      proposalDecision.value = { response, error: null }
      // The server's status is applied, never assumed: `failed` stays failed.
      applyProposalStatus(response.status)
    } catch (caught) {
      const apiError = toApiError(caught)
      if (apiError.status === 409) {
        // Already decided elsewhere: reload the stored state instead of guessing it.
        await openProposal(proposal.id)
      }
      // Set after the reload, which clears it.
      proposalDecision.value = { response: null, error: apiError }
    } finally {
      proposalApproving.value = false
    }
  }

  async function rejectCurrentProposal(): Promise<void> {
    const proposal = currentProposal.value
    if (!proposal || proposalRejecting.value) {
      return
    }
    proposalRejecting.value = true
    try {
      const response = await rejectProposal(proposal.id)
      proposalDecision.value = { response, error: null }
      applyProposalStatus(response.status)
    } catch (caught) {
      const apiError = toApiError(caught)
      proposalDecision.value = { response: null, error: apiError }
    } finally {
      proposalRejecting.value = false
    }
  }

  /** Applies the status the server returned to the open proposal and the list. */
  function applyProposalStatus(status: CalendarProposalStatus): void {
    if (currentProposal.value) {
      const updated = { ...currentProposal.value, status }
      currentProposal.value = updated
      upsertProposal(updated)
    }
  }

  function upsertProposal(proposal: CalendarProposalResponse): void {
    const exists = proposals.value.some((item) => item.id === proposal.id)
    proposals.value = exists
      ? proposals.value.map((item) => (item.id === proposal.id ? proposal : item))
      : [proposal, ...proposals.value]
  }

  return {
    viewMode,
    viewDate,
    dayView,
    weekView,
    viewLoading,
    viewError,
    mode,
    timeZone,
    selectedEvent,
    eventMode,
    eventLoading,
    eventError,
    proposals,
    proposalsStatus,
    proposalsLoading,
    proposalsError,
    currentProposal,
    proposalLoading,
    proposalError,
    proposalSaving,
    proposalFieldErrors,
    proposalOtherErrors,
    proposalRejecting,
    proposalApproving,
    proposalDecision,
    creating,
    createError,
    createFieldErrors,
    createdProposal,
    currentView,
    isFake,
    proposalIsProposed,
    loadDay,
    loadWeek,
    loadView,
    reloadView,
    openEvent,
    loadProposals,
    openProposal,
    createNewProposal,
    saveProposal,
    approveCurrentProposal,
    rejectCurrentProposal,
  }
})
