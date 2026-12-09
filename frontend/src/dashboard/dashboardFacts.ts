/**
 * Pure helpers of the Dashboard (design-tracking.md R-02): the greeting, the KPI texts, the
 * one-line fact sentence, the timeline tones, the calendar strip geometry and the proposal
 * labels.
 *
 * Everything here only formats data the API returned. No text is interpreted, no number is
 * invented: a value the app does not have is shown as "—" (NO_VALUE).
 */

import { addDays } from '../calendar/calendarView'
import type {
  DailyPlanBlockResponse,
  DashboardTaskItem,
  DashboardTaskSections,
  PlanSuggestionDecisionResponse,
  PlanSuggestionResponse,
  TimeInterval,
} from '../services/dashboardApi'
import type { CalendarProposalStatus } from '../services/calendarApi'
import type { PillTone } from '../ui/Pill.vue'

/** What a missing value looks like (the KPI row when the calendar is not readable). */
export const NO_VALUE = '—'

/** `Good morning, Alex.` (or `Good morning.` without a name), in the browser's local time. */
export function greetingFor(now: Date, name: string): string {
  const hour = now.getHours()
  const part = hour < 12 ? 'morning' : hour < 18 ? 'afternoon' : 'evening'
  const trimmed = name.trim()
  return trimmed === '' ? `Good ${part}.` : `Good ${part}, ${trimmed}.`
}

/** A duration as the KPI shows it: `8h`, `2h 30m`, `45m`, `0m`. */
export function formatFreeDuration(minutes: number): string {
  const total = Math.max(0, Math.round(minutes))
  const hours = Math.floor(total / 60)
  const rest = total % 60
  if (hours === 0) {
    return `${rest}m`
  }
  return rest === 0 ? `${hours}h` : `${hours}h ${rest}m`
}

/** The length of one interval in minutes (0 when unreadable). */
export function intervalMinutes(interval: TimeInterval): number {
  const start = Date.parse(interval.start)
  const end = Date.parse(interval.end)
  return Number.isNaN(start) || Number.isNaN(end) ? 0 : Math.max(0, Math.round((end - start) / 60000))
}

/** The total free time of the briefing's free slots, in minutes. */
export function freeMinutesOf(slots: TimeInterval[]): number {
  return slots.reduce((total, slot) => total + intervalMinutes(slot), 0)
}

/**
 * The one-line fact sentence of the header, built only from briefing numbers: the overdue count
 * and the free time today (null when the calendar is not readable). No AI text goes into it.
 */
export function factSentence(overdue: number, freeToday: number | null): string {
  const overdueText =
    overdue === 0 ? null : overdue === 1 ? 'One thing is overdue' : `${overdue} things are overdue`

  if (freeToday === null) {
    return overdueText ? `${overdueText}.` : 'Nothing is overdue.'
  }
  if (freeToday > 0) {
    const free = formatFreeDuration(freeToday)
    return overdueText ? `${overdueText}, but you have ${free} free today.` : `You have ${free} free today.`
  }
  return overdueText ? `${overdueText}.` : 'Nothing is overdue, and today is fully booked.'
}

// --- Timeline ---------------------------------------------------------------------------------

/** The accent of one timeline block, by the state of its task. */
export type TimelineTone = 'danger' | 'success' | 'warning' | 'primary'

/** The left accent border of each tone (static classes, so Tailwind keeps them). */
export const TIMELINE_ACCENT: Record<TimelineTone, string> = {
  danger: 'border-l-danger',
  success: 'border-l-success',
  warning: 'border-l-warning',
  primary: 'border-l-primary',
}

/** Every task of the briefing sections, once each. */
export function allTasks(sections: DashboardTaskSections): DashboardTaskItem[] {
  return [
    ...sections.overdue,
    ...sections.dueToday,
    ...sections.highPriority,
    ...sections.inProgress,
  ]
}

/** A task title with its link: `/tasks/{id}/edit` when the id is known, else null (B-009). */
export interface TaskLink {
  id: string
  title: string
  to: string | null
}

/** The link of a task title: the edit page of a known task, no link for an unknown one. */
export function taskLinkOf(task: { id: string; title: string }): TaskLink {
  return { id: task.id, title: task.title, to: task.id ? `/tasks/${task.id}/edit` : null }
}

/** The `yyyy-MM-dd` of a date shifted by days, compared as days (no zone, no clock). */
function dayNumber(date: string): number {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date)
  if (!match) {
    return Number.NaN
  }
  return Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])) / 86400000
}

/** True when the due date is at most `days` days after the plan date (a past date too). */
export function dueWithin(dueDate: string | null, planDate: string, days: number): boolean {
  if (!dueDate) {
    return false
  }
  const due = dayNumber(dueDate)
  const base = dayNumber(planDate)
  if (Number.isNaN(due) || Number.isNaN(base)) {
    return false
  }
  return due <= base + days
}

/**
 * The state of a block's task: overdue (danger), in progress (success), due within 2 days
 * (warning), anything else (primary).
 */
export function taskTone(
  sections: DashboardTaskSections,
  taskId: string,
  planDate: string,
): TimelineTone {
  if (sections.overdue.some((item) => item.id === taskId)) {
    return 'danger'
  }
  if (sections.inProgress.some((item) => item.id === taskId)) {
    return 'success'
  }
  const task = allTasks(sections).find((item) => item.id === taskId)
  if (task && dueWithin(task.dueDate, planDate, 2)) {
    return 'warning'
  }
  return 'primary'
}

/** The status pill of a block (`Overdue`, `In progress`, `Due soon`), or null. */
export function taskPill(
  sections: DashboardTaskSections,
  taskId: string,
  planDate: string,
): { label: string; tone: PillTone } | null {
  switch (taskTone(sections, taskId, planDate)) {
    case 'danger':
      return { label: 'Overdue', tone: 'danger' }
    case 'success':
      return { label: 'In progress', tone: 'success' }
    case 'warning':
      return { label: 'Due soon', tone: 'warning' }
    default:
      return null
  }
}

/** The wall-clock minutes of an RFC3339 value as written (`11:00` -> 660). */
export function wallMinutes(iso: string): number {
  const match = /T(\d{2}):(\d{2})/.exec(iso)
  return match ? Number(match[1]) * 60 + Number(match[2]) : 0
}

/** A block's length in minutes (at least 1, so a bad range still shows). */
export function blockMinutes(block: DailyPlanBlockResponse): number {
  return Math.max(1, wallMinutes(block.end) - wallMinutes(block.start))
}

/**
 * The axis of the timeline, in minutes from midnight, clamped to the blocks: from the hour of
 * the first start to the hour after the last end (a 09:00-14:00 plan gives 09:00..15:00). With
 * no block the axis is empty (start = end = 0, nothing to draw). Kept for the layout's callers
 * and tests; the blocks themselves are drawn in flow (see timelineLayout).
 */
export function timelineAxis(blocks: DailyPlanBlockResponse[]): { start: number; end: number } {
  if (blocks.length === 0) {
    return { start: 0, end: 0 }
  }
  let first = Number.POSITIVE_INFINITY
  let last = Number.NEGATIVE_INFINITY
  for (const block of blocks) {
    const blockStart = wallMinutes(block.start)
    first = Math.min(first, blockStart)
    last = Math.max(last, blockStart + blockMinutes(block))
  }
  const start = Math.floor(first / 60) * 60
  // The hour *after* the last end: a plan ending at 14:00 draws up to 15:00.
  const end = Math.floor(last / 60) * 60 + 60
  return { start, end: Math.max(end, start + 60) }
}

/** The whole hours of the axis, for the labels (`07:00`, `08:00`, ...). */
export function axisHours(axis: { start: number; end: number }): number[] {
  const hours: number[] = []
  const first = Math.ceil(axis.start / 60)
  const last = Math.floor(axis.end / 60)
  for (let hour = first; hour <= last; hour++) {
    hours.push(hour * 60)
  }
  return hours
}

/** `HH:mm` of minutes from midnight (24h, never the browser locale). */
export function clockText(minutes: number): string {
  const wrapped = ((minutes % 1440) + 1440) % 1440
  return `${String(Math.floor(wrapped / 60)).padStart(2, '0')}:${String(wrapped % 60).padStart(2, '0')}`
}

/** One pixel per minute: a 60-minute block is 60px high, an hour gap is 60px. */
export const PX_PER_MINUTE = 1

/** The smallest height of a block (a 15-minute block still shows its content). */
export const BLOCK_MIN_HEIGHT = 44

/** A block of 45 minutes or less gets the compact layout. */
export const COMPACT_MAX_MINUTES = 45

/**
 * One block of the timeline, in normal document flow (no absolute positioning): the blocks are
 * rendered in start order, each with its own gap above it and a minimum height.
 */
export interface TimelineBlockBox {
  /** The index of the block in the plan (its proposal state is keyed by it). */
  index: number
  /** The space before the block, as `margin-top`: (its start - the previous block's end) px. */
  gapPx: number
  /** The minimum height of the block: its duration in px (60 per hour), at least 44px. */
  minHeightPx: number
  /** True for a block of 45 minutes or less (one-line content, icon button). */
  compact: boolean
}

/**
 * The blocks of the timeline, in start order, as flow items. Nothing is positioned absolutely,
 * so a block can never overlap another:
 *
 * - `minHeightPx` is the block's duration (60px per hour, at least 44px) and the block grows
 *   with its content;
 * - `gapPx` is the idle time before it (its start minus the previous block's end, 60px per
 *   hour, never negative: an overlapping plan is stacked back to back); the first block has
 *   no gap, its left gutter shows its start time;
 * - a block of 45 minutes or less is compact.
 */
export function timelineLayout(blocks: DailyPlanBlockResponse[]): TimelineBlockBox[] {
  const ordered = blocks
    .map((block, index) => ({ block, index }))
    .sort((left, right) => {
      const byStart = wallMinutes(left.block.start) - wallMinutes(right.block.start)
      return byStart === 0 ? left.index - right.index : byStart
    })

  let previousEnd = Number.NEGATIVE_INFINITY
  return ordered.map(({ block, index }) => {
    const start = wallMinutes(block.start)
    const end = start + blockMinutes(block)
    const gapPx = previousEnd === Number.NEGATIVE_INFINITY ? 0 : Math.max(0, start - previousEnd) * PX_PER_MINUTE
    previousEnd = Math.max(previousEnd, end)
    return {
      index,
      gapPx,
      minHeightPx: Math.max(BLOCK_MIN_HEIGHT, blockMinutes(block) * PX_PER_MINUTE),
      compact: blockMinutes(block) <= COMPACT_MAX_MINUTES,
    }
  })
}

/** True when the block has not started yet (its proposal can still be made). */
export function isFutureBlock(block: DailyPlanBlockResponse, now: Date): boolean {
  const start = Date.parse(block.start)
  return !Number.isNaN(start) && start > now.getTime()
}

// --- Calendar strip ---------------------------------------------------------------------------

/** One segment of the free/busy bar. */
export interface StripSegment {
  kind: 'free' | 'busy'
  /** Minutes from midnight (the end may pass 24h for an interval across midnight). */
  start: number
  end: number
}

/** The span the strip covers: the working day by default, widened to the shown intervals. */
export function stripWindow(busy: TimeInterval[], free: TimeInterval[]): { start: number; end: number } {
  const spans = [...busy.map(toSpan), ...free.map(toSpan)].filter((span) => span !== null)
  if (spans.length === 0) {
    return { start: 9 * 60, end: 17 * 60 }
  }
  return {
    start: Math.min(...spans.map((span) => span!.start)),
    end: Math.max(...spans.map((span) => span!.end)),
  }
}

function toSpan(interval: TimeInterval): { start: number; end: number } | null {
  const start = wallMinutes(interval.start)
  let end = wallMinutes(interval.end)
  if (end <= start) {
    end += 24 * 60
  }
  return { start, end }
}

/** The bar's segments: busy intervals (primary) and free slots (success-soft), by start. */
export function stripSegments(busy: TimeInterval[], free: TimeInterval[]): StripSegment[] {
  const segments: StripSegment[] = []
  for (const interval of busy) {
    const span = toSpan(interval)
    if (span) {
      segments.push({ kind: 'busy', ...span })
    }
  }
  for (const interval of free) {
    const span = toSpan(interval)
    if (span) {
      segments.push({ kind: 'free', ...span })
    }
  }
  return segments.sort((left, right) => left.start - right.start)
}

/** The position of a segment in the window, as CSS percentages. */
export function segmentStyle(
  segment: StripSegment,
  window: { start: number; end: number },
): { left: string; width: string } {
  const span = Math.max(1, window.end - window.start)
  const left = Math.max(0, segment.start - window.start)
  const width = Math.min(span - left, segment.end - segment.start)
  return {
    left: `${(left / span) * 100}%`,
    width: `${(Math.max(width, 0) / span) * 100}%`,
  }
}

// --- Proposals --------------------------------------------------------------------------------

/** The label of a plan block's proposal status (never a claim beyond the server's status). */
export function proposalStatusLabel(status: CalendarProposalStatus | null): string {
  switch (status) {
    case 'proposed':
      return 'Proposed'
    case 'approving':
      return 'Approving'
    case 'created':
      return 'Added to calendar'
    case 'failed':
      return 'Failed'
    case 'rejected':
      return 'Rejected'
    default:
      return ''
  }
}

/** The pill tone of a proposal status. */
export function proposalStatusTone(status: CalendarProposalStatus | null): PillTone {
  switch (status) {
    case 'proposed':
      return 'primary'
    case 'approving':
      return 'warning'
    case 'created':
      return 'success'
    case 'failed':
      return 'danger'
    case 'rejected':
      return 'muted'
    default:
      return 'neutral'
  }
}

// --- Summary ----------------------------------------------------------------------------------

/** The busy time of the summary as hours and minutes (`2 h 30 min`, `45 min`). */
export function busyText(minutes: number): string {
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  if (hours === 0) {
    return `${rest} min`
  }
  return rest === 0 ? `${hours} h` : `${hours} h ${rest} min`
}

/** The note of a calendar state that is not `ok` (null when it is `ok` or unknown). */
export function calendarStateNote(state: string | null): string | null {
  switch (state) {
    case 'notConnected':
      return 'Google is not connected.'
    case 'permissionMissing':
      return 'Calendar is not allowed yet.'
    case 'unavailable':
      return 'Calendar could not be read right now.'
    default:
      return null
  }
}

/** The plan date shifted by a day, re-exported so the components share one date helper. */
export { addDays }

// --- Suggestions ------------------------------------------------------------------------------

/** The one-line outcome banner of a suggestion, or null. */
export interface SuggestionBanner {
  text: string
  tone: 'success' | 'danger' | 'muted'
  /** `applied`, `not-applied`, `rejected`, `superseded`, `already-decided` or `error`. */
  kind: string
}

/** The text of a superseded suggestion. */
export const SUPERSEDED_TEXT = 'Superseded by a newer plan'

/**
 * The one-line banner of a decided suggestion, from the stored status alone (a suggestion
 * loaded as already decided) or from the server's answer of a decision made in this session:
 *
 * - applied: "✓ Applied: <kind line> · <task title>" (the server's message when it has one),
 * - failed:  "Not applied: <code>" (the code, never a claim that it worked),
 * - rejected: "Rejected",
 * - superseded: "Superseded by a newer plan".
 *
 * A `proposed` or `approving` suggestion has no banner (null).
 */
export function suggestionBanner(
  suggestion: PlanSuggestionResponse,
  kindText: string,
  response?: PlanSuggestionDecisionResponse | null,
): SuggestionBanner | null {
  const status = response?.status ?? suggestion.status
  switch (status) {
    case 'applied': {
      const detail = response?.message
        ? response.message
        : [kindText, suggestion.taskTitle].filter((part) => part !== '').join(' · ')
      return { text: `✓ Applied: ${detail}`, tone: 'success', kind: 'applied' }
    }
    case 'failed':
      return {
        text: `Not applied: ${response?.errorCode ?? 'failed'}`,
        tone: 'danger',
        kind: 'not-applied',
      }
    case 'rejected':
      return { text: 'Rejected', tone: 'muted', kind: 'rejected' }
    case 'superseded':
      return { text: SUPERSEDED_TEXT, tone: 'muted', kind: 'superseded' }
    default:
      return null
  }
}
