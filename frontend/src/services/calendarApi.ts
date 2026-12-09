/**
 * Typed client for the Calendar module
 * (`backend/src/PersonalExecutive.Api/Modules/Calendar/CalendarEndpoints.cs` and
 * `CalendarProposalEndpoints.cs`).
 *
 * The DTOs mirror the C# records of `CalendarDtos.cs`: camelCase JSON, `mode` a string
 * (`fake|live`), the proposal `status` a camelCase string
 * (`proposed|approving|created|failed|rejected`), `conflictCheck` a string
 * (`checked|unavailable|not_checked`) and timestamps as ISO strings with an offset.
 *
 * Every text of an event (summary, description, location) is untrusted data: these functions
 * only move it, they never interpret it. Every function throws `ApiError` on failure (see
 * `http.ts`); a 409 with the code `calendar_permission_missing` is turned into
 * `CalendarPermissionMissingError`, and any other 409 stays an `ApiError` (a conflict).
 */

import { requestJson, ApiError, type ApiRequestOptions } from './http'

/** The stable problem code of a missing Calendar scope (D-012). */
export const CALENDAR_PERMISSION_MISSING = 'calendar_permission_missing'

/** What a client can say about its data: `fake` means demo data, `live` a real Google call. */
export type CalendarMode = 'fake' | 'live'

/** One event in a day/week response (the backend's `CalendarEventSummary`). */
export interface CalendarEventSummary {
  id: string
  summary: string | null
  location: string | null
  start: string
  end: string
  allDay: boolean
  busy: boolean
  status: string
  myResponseStatus: string | null
  htmlLink: string | null
  conflictIds: string[]
}

/** One conflict: the two overlapping busy event ids and their overlap interval. */
export interface CalendarConflictEntry {
  eventIds: string[]
  start: string
  end: string
}

/** `GET /api/calendar/day` and `/week`: the window, the events and the conflicts. */
export interface CalendarViewResponse {
  mode: CalendarMode
  timeZone: string
  from: string
  to: string
  events: CalendarEventSummary[]
  conflicts: CalendarConflictEntry[]
}

/** One event, read: the list fields plus the plain-text description and organizer flag. */
export interface CalendarEventDetail {
  id: string
  status: string
  summary: string | null
  description: string | null
  location: string | null
  start: string
  end: string
  allDay: boolean
  busy: boolean
  transparency: string
  myResponseStatus: string | null
  organizerSelf: boolean
  htmlLink: string | null
}

/** `GET /api/calendar/events/{id}`. */
export interface CalendarEventResponse {
  mode: CalendarMode
  item: CalendarEventDetail
}

/** The lifecycle of one local proposal (the backend's `CalendarProposalStatus`). */
export type CalendarProposalStatus = 'proposed' | 'approving' | 'created' | 'failed' | 'rejected'

/** A busy event that overlaps a proposal (id and summary only). */
export interface ProposalConflictEntry {
  id: string
  summary: string | null
}

/** The values of `conflictCheck`: `checked`, `unavailable` or `not_checked`. */
export type ConflictCheck = 'checked' | 'unavailable' | 'not_checked'

/** A local proposal; it reaches Google only through `approveProposal`. */
export interface CalendarProposalResponse {
  id: string
  summary: string
  description: string | null
  location: string | null
  start: string
  end: string
  timeZone: string
  status: CalendarProposalStatus
  googleEventId: string | null
  htmlLink: string | null
  errorCode: string | null
  source: string
  createdAt: string
  updatedAt: string
  conflictsWith: ProposalConflictEntry[]
  conflictCheck: ConflictCheck
}

/** The honest outcome of an approve or reject: created only when Google confirmed it. */
export interface CalendarProposalDecisionResponse {
  id: string
  status: CalendarProposalStatus
  googleEventId: string | null
  htmlLink: string | null
  errorCode: string | null
  message: string
}

/** Body of `POST /api/calendar/proposals` and `PUT /api/calendar/proposals/{id}`. */
export interface CalendarProposalInput {
  summary: string
  description?: string | null
  location?: string | null
  /** RFC3339 with an offset, e.g. `2026-03-29T10:00:00+02:00`. */
  start: string
  end: string
}

/**
 * A 409 whose problem code is `calendar_permission_missing`: the stored grant has no Calendar
 * scope. The fix is to reconnect Google (the settings page), not to retry.
 */
export class CalendarPermissionMissingError extends ApiError {
  constructor(error: ApiError) {
    super(error.message, {
      status: error.status,
      title: error.title,
      detail: error.detail,
      errors: error.errors,
      code: error.code,
      type: error.type,
    })
    this.name = 'CalendarPermissionMissingError'
  }
}

/** True when a caught value is the missing Calendar scope (by code, or by the type's last part). */
export function isCalendarPermissionMissing(caught: unknown): caught is CalendarPermissionMissingError {
  return (
    caught instanceof CalendarPermissionMissingError ||
    (caught instanceof ApiError &&
      (caught.code === CALENDAR_PERMISSION_MISSING ||
        caught.type?.endsWith(`/${CALENDAR_PERMISSION_MISSING}`) === true))
  )
}

export type CalendarApiOptions = Pick<ApiRequestOptions, 'fetchImpl' | 'signal'>

function path(segment: string): string {
  return encodeURIComponent(segment)
}

/** Runs one request and maps the permission-missing 409 to its own typed error. */
async function call<T>(request: () => Promise<T>): Promise<T> {
  try {
    return await request()
  } catch (caught) {
    if (isCalendarPermissionMissing(caught)) {
      throw caught instanceof CalendarPermissionMissingError
        ? caught
        : new CalendarPermissionMissingError(caught)
    }
    throw caught
  }
}

/** One day (default: today in the calendar's zone) as `yyyy-MM-dd`. */
export async function getDay(
  date?: string | null,
  options: CalendarApiOptions = {},
): Promise<CalendarViewResponse> {
  return call(() =>
    requestJson<CalendarViewResponse>('/calendar/day', { query: { date: date ?? undefined }, ...options }),
  )
}

/** One week from a Monday (default: this week) as `yyyy-MM-dd`. */
export async function getWeek(
  start?: string | null,
  options: CalendarApiOptions = {},
): Promise<CalendarViewResponse> {
  return call(() =>
    requestJson<CalendarViewResponse>('/calendar/week', {
      query: { start: start ?? undefined },
      ...options,
    }),
  )
}

/** One event with its plain-text description (a 404 is an ApiError with `isNotFound`). */
export async function getEvent(
  id: string,
  options: CalendarApiOptions = {},
): Promise<CalendarEventResponse> {
  return call(() => requestJson<CalendarEventResponse>(`/calendar/events/${path(id)}`, options))
}

/** Stores a proposal only: nothing is created in Google Calendar by this call. */
export async function createProposal(
  input: CalendarProposalInput,
  options: CalendarApiOptions = {},
): Promise<CalendarProposalResponse> {
  return call(() =>
    requestJson<CalendarProposalResponse>('/calendar/proposals', {
      method: 'POST',
      body: {
        summary: input.summary,
        description: input.description ?? null,
        location: input.location ?? null,
        start: input.start,
        end: input.end,
      },
      ...options,
    }),
  )
}

/** The local proposals, newest first, optionally one status. */
export async function listProposals(
  status?: CalendarProposalStatus | null,
  options: CalendarApiOptions = {},
): Promise<CalendarProposalResponse[]> {
  return call(() =>
    requestJson<CalendarProposalResponse[]>('/calendar/proposals', {
      query: { status: status ?? undefined },
      ...options,
    }),
  )
}

export async function getProposal(
  id: string,
  options: CalendarApiOptions = {},
): Promise<CalendarProposalResponse> {
  return call(() => requestJson<CalendarProposalResponse>(`/calendar/proposals/${path(id)}`, options))
}

/** Edits a proposed event; a 400 carries every field error, a 409 means it is not proposed. */
export async function updateProposal(
  id: string,
  input: CalendarProposalInput,
  options: CalendarApiOptions = {},
): Promise<CalendarProposalResponse> {
  return call(() =>
    requestJson<CalendarProposalResponse>(`/calendar/proposals/${path(id)}`, {
      method: 'PUT',
      body: {
        summary: input.summary,
        description: input.description ?? null,
        location: input.location ?? null,
        start: input.start,
        end: input.end,
      },
      ...options,
    }),
  )
}

/**
 * The one calendar write: creates the event in Google Calendar exactly once, with no
 * invitations. Call it only from an explicit confirmation. A 409 means it was already decided.
 */
export async function approveProposal(
  id: string,
  options: CalendarApiOptions = {},
): Promise<CalendarProposalDecisionResponse> {
  return call(() =>
    requestJson<CalendarProposalDecisionResponse>(`/calendar/proposals/${path(id)}/approve`, {
      method: 'POST',
      ...options,
    }),
  )
}

/** Rejects a proposed event: nothing is created. A 409 means it was already decided. */
export async function rejectProposal(
  id: string,
  options: CalendarApiOptions = {},
): Promise<CalendarProposalDecisionResponse> {
  return call(() =>
    requestJson<CalendarProposalDecisionResponse>(`/calendar/proposals/${path(id)}/reject`, {
      method: 'POST',
      ...options,
    }),
  )
}
