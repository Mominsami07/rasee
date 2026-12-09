import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { ApiError } from '../services/http'
import { toApiError } from './tasks'
import {
  approveSuggestion,
  createPlan,
  getBriefing,
  getLatestPlan,
  getSummary,
  rejectSuggestion,
  isAlreadyDecided,
  type DailyPlanResponse,
  type DashboardBriefingResponse,
  type DashboardSummaryResponse,
  type PlanSuggestionDecisionResponse,
  type PlanSuggestionStatus,
} from '../services/dashboardApi'

/**
 * The visible outcome of one suggestion decision. The response carries the server's status
 * (`applied`, `failed`, `rejected`...); a 409 has no response at all, only the error.
 */
export interface SuggestionOutcome {
  /** The server's answer, exactly as sent (null when the request failed). */
  response: PlanSuggestionDecisionResponse | null
  /** The failure of the request (409, 5xx, network...), if any. */
  error: ApiError | null
  /** True from the click until the answer (the card's buttons are disabled meanwhile). */
  busy: boolean
}

/**
 * The dashboard store: the briefing facts, the summary, the newest plan of the date and the
 * per-suggestion decisions.
 *
 * Every operation has its own loading flag and error, so a slow plan never blocks the facts.
 * The server's answers are the only truth: a suggestion is shown as Applied only when the
 * approve response says so, and a 409 reloads the stored plan (it was decided elsewhere).
 */
export const useDashboardStore = defineStore('dashboard', () => {
  // --- Briefing and summary facts -------------------------------------------
  const briefing = ref<DashboardBriefingResponse | null>(null)
  const briefingLoading = ref(false)
  const briefingError = ref<ApiError | null>(null)

  const summary = ref<DashboardSummaryResponse | null>(null)
  const summaryLoading = ref(false)
  const summaryError = ref<ApiError | null>(null)

  // --- The newest plan of the date ------------------------------------------
  const latestPlan = ref<DailyPlanResponse | null>(null)
  const latestPlanLoading = ref(false)
  const latestPlanError = ref<ApiError | null>(null)

  const generating = ref(false)
  const generateError = ref<ApiError | null>(null)

  /** One outcome per suggestion id; a missing entry means "nothing decided here yet". */
  const suggestionOutcomes = ref<Record<string, SuggestionOutcome>>({})

  let factsSequence = 0
  let planSequence = 0

  // --- Derived -------------------------------------------------------------
  /** The plan shown: the newest stored one (it is replaced by a generated one). */
  const plan = computed(() => latestPlan.value)

  const hasPlan = computed(() => plan.value !== null)

  /** True when any suggestion decision is in flight (the generate button waits too). */
  const deciding = computed(() =>
    Object.values(suggestionOutcomes.value).some((outcome) => outcome.busy),
  )

  function outcomeOf(id: string): SuggestionOutcome | undefined {
    return suggestionOutcomes.value[id]
  }

  // --- Facts ---------------------------------------------------------------
  /** Loads the briefing and the summary of one date (both independently, both kept). */
  async function loadFacts(date: string | null): Promise<void> {
    const sequence = ++factsSequence
    briefingLoading.value = true
    summaryLoading.value = true
    briefingError.value = null
    summaryError.value = null

    const [briefingResult, summaryResult] = await Promise.allSettled([
      getBriefing(date),
      getSummary(date),
    ])

    if (sequence !== factsSequence) {
      return
    }

    if (briefingResult.status === 'fulfilled') {
      briefing.value = briefingResult.value
    } else {
      briefing.value = null
      briefingError.value = toApiError(briefingResult.reason)
    }

    if (summaryResult.status === 'fulfilled') {
      summary.value = summaryResult.value
    } else {
      summary.value = null
      summaryError.value = toApiError(summaryResult.reason)
    }

    briefingLoading.value = false
    summaryLoading.value = false
  }

  // --- The plan ------------------------------------------------------------
  /**
   * Loads the newest plan of the date (null when there is none). A generation in flight is not
   * overwritten by a late read.
   */
  async function loadLatestPlan(date: string | null): Promise<void> {
    const sequence = ++planSequence
    latestPlanLoading.value = true
    latestPlanError.value = null
    suggestionOutcomes.value = {}
    try {
      const response = await getLatestPlan(date)
      if (sequence !== planSequence) {
        return
      }
      latestPlan.value = response
    } catch (caught) {
      if (sequence !== planSequence) {
        return
      }
      latestPlan.value = null
      latestPlanError.value = toApiError(caught)
    } finally {
      if (sequence === planSequence) {
        latestPlanLoading.value = false
      }
    }
  }

  /** Reloads the shown plan by id (after a 409, so the stored state is never guessed). */
  async function refreshPlan(): Promise<void> {
    const current = latestPlan.value
    if (!current) {
      return
    }
    const sequence = ++planSequence
    try {
      const response = await getLatestPlan(current.date)
      if (sequence === planSequence) {
        latestPlan.value = response
      }
    } catch (caught) {
      if (sequence === planSequence) {
        latestPlanError.value = toApiError(caught)
      }
    }
  }

  /**
   * Generates a plan for the date (one AI call). A success replaces the shown plan; a failure
   * keeps the old one and its error is shown plainly.
   */
  async function generate(date: string | null): Promise<DailyPlanResponse | null> {
    if (generating.value) {
      return null
    }
    const sequence = ++planSequence
    generating.value = true
    generateError.value = null
    try {
      const response = await createPlan(date)
      if (sequence === planSequence) {
        latestPlan.value = response
        latestPlanError.value = null
        suggestionOutcomes.value = {}
      }
      return response
    } catch (caught) {
      if (sequence === planSequence) {
        generateError.value = toApiError(caught)
      }
      return null
    } finally {
      if (sequence === planSequence) {
        generating.value = false
      }
    }
  }

  // --- Suggestion decisions ------------------------------------------------
  /**
   * Approves one suggestion. The outcome is the server's: Applied only when the response says
   * `applied`; a failed approve says `failed` with its error code. A 409 reloads the plan and
   * keeps the "already decided" error (never Applied).
   */
  async function approve(id: string): Promise<void> {
    await decide(id, () => approveSuggestion(id))
  }

  /** Rejects one suggestion: nothing changes in the tasks. */
  async function reject(id: string): Promise<void> {
    await decide(id, () => rejectSuggestion(id))
  }

  async function decide(
    id: string,
    request: () => Promise<PlanSuggestionDecisionResponse>,
  ): Promise<void> {
    if (suggestionOutcomes.value[id]?.busy) {
      return
    }
    suggestionOutcomes.value = {
      ...suggestionOutcomes.value,
      [id]: { response: null, error: null, busy: true },
    }
    try {
      const response = await request()
      suggestionOutcomes.value = {
        ...suggestionOutcomes.value,
        [id]: { response, error: null, busy: false },
      }
      applySuggestionStatus(id, response.status)
    } catch (caught) {
      const apiError = toApiError(caught)
      suggestionOutcomes.value = {
        ...suggestionOutcomes.value,
        [id]: { response: null, error: apiError, busy: false },
      }
      if (isAlreadyDecided(caught) || apiError.status === 409) {
        // Decided elsewhere: the stored plan is reloaded instead of guessing the outcome.
        await refreshPlan()
      }
    }
  }

  /** Applies the status the server returned to the shown plan (never an assumed one). */
  function applySuggestionStatus(id: string, status: PlanSuggestionStatus): void {
    const current = latestPlan.value
    if (!current) {
      return
    }
    latestPlan.value = {
      ...current,
      suggestions: current.suggestions.map((suggestion) =>
        suggestion.id === id ? { ...suggestion, status } : suggestion,
      ),
    }
  }

  /** Forgets the shown data (a date change loads new data anyway; a test resets this way). */
  function reset(): void {
    briefing.value = null
    briefingError.value = null
    summary.value = null
    summaryError.value = null
    latestPlan.value = null
    latestPlanError.value = null
    generateError.value = null
    suggestionOutcomes.value = {}
  }

  return {
    briefing,
    briefingLoading,
    briefingError,
    summary,
    summaryLoading,
    summaryError,
    latestPlan,
    latestPlanLoading,
    latestPlanError,
    generating,
    generateError,
    suggestionOutcomes,
    plan,
    hasPlan,
    deciding,
    outcomeOf,
    loadFacts,
    loadLatestPlan,
    refreshPlan,
    generate,
    approve,
    reject,
    reset,
  }
})
