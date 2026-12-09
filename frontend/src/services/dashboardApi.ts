/**
 * Typed client for the Dashboard module
 * (`backend/src/PersonalExecutive.Api/Modules/Dashboard/DashboardEndpoints.cs` and
 * `DailyPlanEndpoints.cs`).
 *
 * The DTOs mirror the C# records of `DashboardDtos.cs` and `DailyPlanDtos.cs`: camelCase JSON,
 * `calendar.state` and the suggestion `status` as strings, dates as `yyyy-MM-dd`, instants as
 * RFC3339 with an offset. Every text (task titles, AI summary, block reasons, suggestions,
 * assumptions) is data: these functions only move it.
 *
 * Every function throws `ApiError` on failure (see `http.ts`), with three typed cases:
 * a 409 of an approve/reject is `SuggestionAlreadyDecidedError`, a 502 of a plan request is
 * `AiAnswerUnreadableError` and a 503 is `AiUnavailableError`. A 400 stays an `ApiError` that
 * carries every field error.
 */

import { ApiError, requestJson, type ApiRequestOptions } from './http'
import type { CalendarEventSummary, CalendarProposalResponse, CalendarProposalStatus } from './calendarApi'
import type { TaskPriority, TaskStatus } from './tasksApi'

/** One time interval (`[start, end)`), as the busy intervals and free slots are returned. */
export interface TimeInterval {
  start: string
  end: string
}

/** The task sections of the briefing (a task appears in at most one of them). */
export interface DashboardTaskSections {
  overdue: DashboardTaskItem[]
  dueToday: DashboardTaskItem[]
  highPriority: DashboardTaskItem[]
  inProgress: DashboardTaskItem[]
}

/** One task of a briefing or summary list: enough to recognise it, never its description. */
export interface DashboardTaskItem {
  id: string
  title: string
  priority: TaskPriority
  dueDate: string | null
  status: TaskStatus
}

/** Counting facts of the task list for the date. */
export interface DashboardTaskCounts {
  overdue: number
  dueToday: number
  open: number
  /**
   * Every in-progress task, wherever the disjoint sections listed it. Optional: an older
   * backend does not send it, and the UI then falls back to `sections.inProgress`.
   */
  inProgress?: number
}

export interface DashboardTasksFacts {
  sections: DashboardTaskSections
  counts: DashboardTaskCounts
  /**
   * Every in-progress task, ordered by the backend (due date, priority, id; at most 20).
   * Optional for the same reason as `counts.inProgress`.
   */
  inProgressTasks?: DashboardTaskItem[]
}

/** The values of `calendar.state`: the calendar was read, or why it was not. */
export type DashboardCalendarState = 'ok' | 'notConnected' | 'permissionMissing' | 'unavailable'

/** The calendar part of the briefing: filled only when `state` is `ok`. */
export interface DashboardCalendarFacts {
  state: DashboardCalendarState
  events: CalendarEventSummary[]
  busy: TimeInterval[]
  allDayEventCount: number
  freeSlots: TimeInterval[]
}

/** `GET /api/dashboard/briefing?date=`: the facts the daily plan is built from. */
export interface DashboardBriefingResponse {
  date: string
  timeZone: string
  generatedAt: string
  tasks: DashboardTasksFacts
  calendar: DashboardCalendarFacts
}

/** The calendar part of the summary: zeros when the state is not `ok`. */
export interface DashboardSummaryCalendar {
  state: DashboardCalendarState
  eventCount: number
  busyMinutes: number
}

/** `GET /api/dashboard/summary?date=`: what happened on that day. */
export interface DashboardSummaryResponse {
  date: string
  timeZone: string
  generatedAt: string
  completed: DashboardTaskItem[]
  created: DashboardTaskItem[]
  stillOverdue: DashboardTaskItem[]
  calendar: DashboardSummaryCalendar
}

/** The lifecycle of one plan suggestion (the backend's `PlanSuggestionStatus`). */
export type PlanSuggestionStatus =
  | 'proposed'
  | 'approving'
  | 'applied'
  | 'failed'
  | 'rejected'
  | 'superseded'

/** The suggestion kinds a plan may propose (`PlanSuggestionKinds`). */
export type PlanSuggestionKind = 'setPriority' | 'setDueDate' | 'setStatus'

/**
 * One kept time block: task, wall-clock range (with the zone's offset) and reason.
 *
 * `proposalId` and `proposalStatus` link the block to its calendar proposal (D-016), both null
 * while the block has none. The status is the proposal's own (`proposed`, `created`, ...): the
 * UI never says an event exists in the calendar unless it is `created`.
 */
export interface DailyPlanBlockResponse {
  taskId: string
  taskTitle: string
  start: string
  end: string
  reason: string
  proposalId: string | null
  proposalStatus: CalendarProposalStatus | null
}

/** One plan suggestion, with its decision fields once decided. */
export interface PlanSuggestionResponse {
  id: string
  kind: PlanSuggestionKind
  taskId: string
  taskTitle: string
  value: string
  reason: string
  status: PlanSuggestionStatus
}

/**
 * A stored plan (`POST /plans`, `GET /plans/latest`, `GET /plans/{id}`): the AI text is a
 * suggestion, never a fact, and `facts` is the briefing it was built from.
 */
export interface DailyPlanResponse {
  id: string
  date: string
  timeZone: string
  model: string
  summary: string
  blocks: DailyPlanBlockResponse[]
  suggestions: PlanSuggestionResponse[]
  assumptions: string[]
  droppedCount: number
  facts: DashboardBriefingResponse
}

/** The honest outcome of an approve or reject. */
export interface PlanSuggestionDecisionResponse {
  id: string
  status: PlanSuggestionStatus
  errorCode: string | null
  message: string
}

/** The fixed text of an unreadable AI answer (a 502). */
export const AI_ANSWER_UNREADABLE = 'The AI answer could not be read'

/** The fixed text of a missing or unavailable AI service (a 503). */
export const AI_UNAVAILABLE = 'AI not configured or unavailable'

/**
 * A 409 of an approve/reject: the suggestion was already decided (or superseded) elsewhere.
 * The fix is to reload the plan, not to retry.
 */
export class SuggestionAlreadyDecidedError extends ApiError {
  constructor(error: ApiError) {
    super(error.message, {
      status: error.status,
      title: error.title,
      detail: error.detail,
      errors: error.errors,
      code: error.code,
      type: error.type,
    })
    this.name = 'SuggestionAlreadyDecidedError'
  }
}

/** A 502 of a plan request: the model answered something the app could not read. */
export class AiAnswerUnreadableError extends ApiError {
  constructor(error: ApiError) {
    super(AI_ANSWER_UNREADABLE, {
      status: error.status,
      title: error.title,
      detail: error.detail,
      errors: error.errors,
      code: error.code,
      type: error.type,
    })
    this.name = 'AiAnswerUnreadableError'
  }
}

/** A 503 of a plan request: the AI service is not configured or unavailable. */
export class AiUnavailableError extends ApiError {
  constructor(error: ApiError) {
    super(AI_UNAVAILABLE, {
      status: error.status,
      title: error.title,
      detail: error.detail,
      errors: error.errors,
      code: error.code,
      type: error.type,
    })
    this.name = 'AiUnavailableError'
  }
}

/** True when a caught value means "already decided": reload the plan. */
export function isAlreadyDecided(caught: unknown): caught is SuggestionAlreadyDecidedError {
  return caught instanceof SuggestionAlreadyDecidedError
}

/** The problem code of a 409 of the plan-block proposal: the block already has a proposal. */
export const BLOCK_ALREADY_PROPOSED = 'block_already_proposed'

/** The problem code of a 409 of the plan-block proposal: a newer plan replaced this one. */
export const PLAN_SUPERSEDED = 'plan_superseded'

/**
 * A 409 `block_already_proposed` of `createBlockProposal`: the block was already turned into a
 * proposal. `proposalId` is the existing proposal (from the problem body), or null when absent.
 */
export class BlockAlreadyProposedError extends ApiError {
  readonly proposalId: string | null

  constructor(error: ApiError) {
    super(error.message, {
      status: error.status,
      title: error.title,
      detail: error.detail,
      errors: error.errors,
      code: error.code,
      type: error.type,
      extensions: error.extensions,
    })
    this.name = 'BlockAlreadyProposedError'
    this.proposalId = error.extension('proposalId')
  }
}

/** A 409 `plan_superseded` of `createBlockProposal`: a newer plan exists for that date. */
export class PlanSupersededError extends ApiError {
  constructor(error: ApiError) {
    super(error.message, {
      status: error.status,
      title: error.title,
      detail: error.detail,
      errors: error.errors,
      code: error.code,
      type: error.type,
      extensions: error.extensions,
    })
    this.name = 'PlanSupersededError'
  }
}

/** The code of a problem: its `code` extension, else the last segment of its type URI. */
function problemCode(error: ApiError): string | null {
  if (error.code) {
    return error.code
  }
  const type = error.type
  return type ? (type.split('/').pop() ?? null) : null
}

export function isBlockAlreadyProposed(caught: unknown): caught is BlockAlreadyProposedError {
  return caught instanceof BlockAlreadyProposedError
}

export function isPlanSuperseded(caught: unknown): caught is PlanSupersededError {
  return caught instanceof PlanSupersededError
}

export type DashboardApiOptions = Pick<ApiRequestOptions, 'fetchImpl' | 'signal'>

/** Maps the typed failures of the Dashboard endpoints and keeps everything else as it is. */
function call<T>(request: () => Promise<T>): Promise<T> {
  return request().catch((caught: unknown) => {
    if (caught instanceof ApiError) {
      if (caught.status === 409) {
        throw new SuggestionAlreadyDecidedError(caught)
      }
      if (caught.status === 502) {
        throw new AiAnswerUnreadableError(caught)
      }
      if (caught.status === 503) {
        throw new AiUnavailableError(caught)
      }
    }
    throw caught
  })
}

/** `GET /api/dashboard/briefing` (the date `yyyy-MM-dd`, null for today in the planning zone). */
export async function getBriefing(
  date?: string | null,
  options: DashboardApiOptions = {},
): Promise<DashboardBriefingResponse> {
  return call(() =>
    requestJson<DashboardBriefingResponse>('/dashboard/briefing', {
      query: { date: date ?? undefined },
      ...options,
    }),
  )
}

/** `GET /api/dashboard/summary` (the date, null for today). */
export async function getSummary(
  date?: string | null,
  options: DashboardApiOptions = {},
): Promise<DashboardSummaryResponse> {
  return call(() =>
    requestJson<DashboardSummaryResponse>('/dashboard/summary', {
      query: { date: date ?? undefined },
      ...options,
    }),
  )
}

/** `POST /api/dashboard/plans`: one AI call; the date must be today or later. */
export async function createPlan(
  date?: string | null,
  options: DashboardApiOptions = {},
): Promise<DailyPlanResponse> {
  return call(() =>
    requestJson<DailyPlanResponse>('/dashboard/plans', {
      method: 'POST',
      body: { date: date ?? null },
      ...options,
    }),
  )
}

/** `GET /api/dashboard/plans/latest`: the newest plan of the date, or null (a 404). */
export async function getLatestPlan(
  date?: string | null,
  options: DashboardApiOptions = {},
): Promise<DailyPlanResponse | null> {
  try {
    return await call(() =>
      requestJson<DailyPlanResponse>('/dashboard/plans/latest', {
        query: { date: date ?? undefined },
        ...options,
      }),
    )
  } catch (caught) {
    if (caught instanceof ApiError && caught.isNotFound) {
      return null
    }
    throw caught
  }
}

/** `GET /api/dashboard/plans/{id}`: one stored plan (a 404 is an ApiError with `isNotFound`). */
export async function getPlan(
  id: string,
  options: DashboardApiOptions = {},
): Promise<DailyPlanResponse> {
  return call(() =>
    requestJson<DailyPlanResponse>(`/dashboard/plans/${encodeURIComponent(id)}`, options),
  )
}

/** `POST /api/dashboard/suggestions/{id}/approve`: applies the stored change exactly once. */
export async function approveSuggestion(
  id: string,
  options: DashboardApiOptions = {},
): Promise<PlanSuggestionDecisionResponse> {
  return call(() =>
    requestJson<PlanSuggestionDecisionResponse>(
      `/dashboard/suggestions/${encodeURIComponent(id)}/approve`,
      { method: 'POST', ...options },
    ),
  )
}

/** `POST /api/dashboard/suggestions/{id}/reject`: nothing changes in the tasks. */
export async function rejectSuggestion(
  id: string,
  options: DashboardApiOptions = {},
): Promise<PlanSuggestionDecisionResponse> {
  return call(() =>
    requestJson<PlanSuggestionDecisionResponse>(
      `/dashboard/suggestions/${encodeURIComponent(id)}/reject`,
      { method: 'POST', ...options },
    ),
  )
}

/**
 * `POST /api/dashboard/plans/{planId}/blocks/{index}/proposal` (D-016): stores a calendar event
 * proposal for one time block. Nothing reaches Google Calendar here; the proposal is reviewed
 * and approved on the Calendar proposals page.
 *
 * The 409s are typed: `BlockAlreadyProposedError` (carrying the existing `proposalId`) and
 * `PlanSupersededError`. A 400 stays an `ApiError` with its field errors (e.g. `start`).
 */
export async function createBlockProposal(
  planId: string,
  index: number,
  options: DashboardApiOptions = {},
): Promise<CalendarProposalResponse> {
  try {
    return await requestJson<CalendarProposalResponse>(
      `/dashboard/plans/${encodeURIComponent(planId)}/blocks/${index}/proposal`,
      { method: 'POST', ...options },
    )
  } catch (caught) {
    if (caught instanceof ApiError && caught.status === 409) {
      const code = problemCode(caught)
      if (code === BLOCK_ALREADY_PROPOSED) {
        throw new BlockAlreadyProposedError(caught)
      }
      if (code === PLAN_SUPERSEDED) {
        throw new PlanSupersededError(caught)
      }
    }
    throw caught
  }
}
