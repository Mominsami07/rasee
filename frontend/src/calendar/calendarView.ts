/**
 * Pure helpers of the calendar views (formatting only; no event text is ever interpreted).
 *
 * Every date and time is formatted in the time zone the API reports for the window
 * (`response.timeZone`, an IANA id), never in the browser's zone, so a day shown in
 * Europe/Berlin is the same day wherever the browser runs. `Intl.DateTimeFormat` is used with
 * that zone (no date library).
 */

import type { CalendarConflictEntry, CalendarEventSummary } from '../services/calendarApi'

/** A date as the API uses it: `yyyy-MM-dd`. */
export type DateKey = string

function parseDateKey(date: DateKey): { year: number; month: number; day: number } {
  const [year, month, day] = date.split('-').map(Number)
  return { year, month, day }
}

/** Calendar arithmetic on a date key (no zone, no DST: a day is added to the calendar). */
export function addDays(date: DateKey, days: number): DateKey {
  const { year, month, day } = parseDateKey(date)
  const shifted = new Date(Date.UTC(year, month - 1, day + days))
  return shifted.toISOString().slice(0, 10)
}

/** Monday of the week of a date (weeks start on Monday, like the API). */
export function mondayOf(date: DateKey): DateKey {
  const { year, month, day } = parseDateKey(date)
  const weekday = new Date(Date.UTC(year, month - 1, day)).getUTCDay()
  const backToMonday = weekday === 0 ? 6 : weekday - 1
  return addDays(date, -backToMonday)
}

/** The zone used for formatting; an unknown id falls back to UTC instead of throwing. */
function safeZone(timeZone: string): string {
  try {
    new Intl.DateTimeFormat('en-GB', { timeZone }).format(0)
    return timeZone
  } catch {
    return 'UTC'
  }
}

function zonedParts(instant: Date, timeZone: string): Record<string, string> {
  const formatter = new Intl.DateTimeFormat('en-US', {
    timeZone: safeZone(timeZone),
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
  })
  const parts: Record<string, string> = {}
  for (const part of formatter.formatToParts(instant)) {
    if (part.type !== 'literal') {
      parts[part.type] = part.value
    }
  }
  return parts
}

/** The `yyyy-MM-dd` of an instant in a zone (never the browser zone). */
export function dateInZone(iso: string, timeZone: string): DateKey {
  const instant = new Date(iso)
  if (Number.isNaN(instant.getTime())) {
    return ''
  }
  const parts = zonedParts(instant, timeZone)
  return `${parts.year}-${parts.month}-${parts.day}`
}

/**
 * Minutes from midnight of an instant in a zone (the wall clock: `600` for 10:00). The seconds
 * are dropped: the grid places events by the minute.
 */
export function minutesInZone(iso: string, timeZone: string): number | null {
  const instant = new Date(iso)
  if (Number.isNaN(instant.getTime())) {
    return null
  }
  const parts = zonedParts(instant, timeZone)
  return Number(parts.hour) * 60 + Number(parts.minute)
}

/** A day number and its weekday: `{ weekday: 'Mon', day: 30 }` (the date itself, no zone). */
export function dayHeading(date: DateKey): { weekday: string; day: number } {
  const { year, month, day } = parseDateKey(date)
  const formatter = new Intl.DateTimeFormat('en-GB', { timeZone: 'UTC', weekday: 'short' })
  return { weekday: formatter.format(new Date(Date.UTC(year, month - 1, day, 12))), day }
}

/** `March 2026` of a date (the month line of the week range label). */
export function monthYearLabel(date: DateKey): string {
  const { year, month, day } = parseDateKey(date)
  return new Intl.DateTimeFormat('en-GB', {
    timeZone: 'UTC',
    month: 'long',
    year: 'numeric',
  }).format(new Date(Date.UTC(year, month - 1, day, 12)))
}

/** The seven days of a week window, starting at `from` read in the zone. */
export function weekDays(fromIso: string, timeZone: string): DateKey[] {
  const first = dateInZone(fromIso, timeZone)
  if (first === '') {
    return []
  }
  return Array.from({ length: 7 }, (_, index) => addDays(first, index))
}

/** One time, `HH:mm`, in the zone. */
export function formatTime(iso: string, timeZone: string): string {
  const instant = new Date(iso)
  if (Number.isNaN(instant.getTime())) {
    return iso
  }
  return new Intl.DateTimeFormat('en-GB', {
    timeZone: safeZone(timeZone),
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  }).format(instant)
}

/** `10:00-10:30` in the zone. */
export function formatTimeRange(startIso: string, endIso: string, timeZone: string): string {
  return `${formatTime(startIso, timeZone)}-${formatTime(endIso, timeZone)}`
}

/** A day heading like `Sunday, 29 March 2026` (the date itself, not an instant). */
export function formatDayLabel(date: DateKey): string {
  const { year, month, day } = parseDateKey(date)
  const formatter = new Intl.DateTimeFormat('en-GB', {
    timeZone: 'UTC',
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  })
  const parts = formatter.formatToParts(new Date(Date.UTC(year, month - 1, day, 12)))
  const part = (type: string) => parts.find((entry) => entry.type === type)?.value ?? ''
  return `${part('weekday')}, ${part('day')} ${part('month')} ${part('year')}`
}

/** A short day heading for a week column, e.g. `Mon 30`. */
export function formatShortDayLabel(date: DateKey): string {
  const { year, month, day } = parseDateKey(date)
  const formatter = new Intl.DateTimeFormat('en-GB', {
    timeZone: 'UTC',
    weekday: 'short',
    day: 'numeric',
  })
  return formatter.format(new Date(Date.UTC(year, month - 1, day, 12)))
}

/**
 * The offset of an RFC3339 value as written (`+02:00`, `-05:00`, `Z`), or null when unreadable.
 * The event detail has no window zone, so its own offset is the zone to show it in.
 */
export function offsetOf(iso: string): string | null {
  const match = /([+-]\d{2}:\d{2}|Z)(?:\[[^\]]*\])?$/.exec(iso.trim())
  return match ? match[1] : null
}

function offsetMinutes(iso: string): number | null {
  const text = offsetOf(iso)
  if (text === null) {
    return null
  }
  if (text === 'Z') {
    return 0
  }
  const sign = text.startsWith('-') ? -1 : 1
  const [hours, minutes] = text.slice(1).split(':').map(Number)
  return sign * (hours * 60 + minutes)
}

/** The wall-clock instant of an RFC3339 value: the instant shifted by its own offset. */
function wallClock(iso: string): Date | null {
  const instant = new Date(iso)
  const offset = offsetMinutes(iso)
  if (Number.isNaN(instant.getTime()) || offset === null) {
    return null
  }
  return new Date(instant.getTime() + offset * 60000)
}

/** `HH:mm` of an RFC3339 value, in the offset it carries (never the browser zone). */
export function formatWallTime(iso: string): string {
  const wall = wallClock(iso)
  if (wall === null) {
    return iso
  }
  return new Intl.DateTimeFormat('en-GB', {
    timeZone: 'UTC',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  }).format(wall)
}

/** `10:00-10:30` of two RFC3339 values, in the offset they carry. */
export function formatWallTimeRange(startIso: string, endIso: string): string {
  return `${formatWallTime(startIso)}-${formatWallTime(endIso)}`
}

/** The day label of an RFC3339 value, in the offset it carries. */
export function formatWallDay(iso: string): string {
  const wall = wallClock(iso)
  if (wall === null) {
    return ''
  }
  return formatDayLabel(wall.toISOString().slice(0, 10))
}

/** All-day events first, then the timed ones by start (and id, for a stable order). */
export function sortDayEvents(events: CalendarEventSummary[]): CalendarEventSummary[] {
  return [...events].sort((a, b) => {
    if (a.allDay !== b.allDay) {
      return a.allDay ? -1 : 1
    }
    const byStart = Date.parse(a.start) - Date.parse(b.start)
    return byStart !== 0 ? byStart : a.id.localeCompare(b.id)
  })
}

/** The events of one day of the week view, in the same order as the day view. */
export function eventsOfDay(
  events: CalendarEventSummary[],
  date: DateKey,
  timeZone: string,
): CalendarEventSummary[] {
  return sortDayEvents(events.filter((event) => dateInZone(event.start, timeZone) === date))
}

/** The display name of an event: its summary, or a marker (never empty). */
export function eventTitle(event: Pick<CalendarEventSummary, 'summary' | 'id'>): string {
  const summary = event.summary?.trim()
  return summary ? summary : '(no title)'
}

/**
 * One conflict as a sentence: `A overlaps B, 10:00-10:30` (the titles of the two events and
 * the overlap interval in the zone).
 */
export function conflictText(
  conflict: CalendarConflictEntry,
  events: CalendarEventSummary[],
  timeZone: string,
): string {
  const titleOf = (id: string): string => {
    const found = events.find((event) => event.id === id)
    return found ? eventTitle(found) : id
  }
  const [first, second] = conflict.eventIds
  const names =
    first !== undefined && second !== undefined
      ? `${titleOf(first)} overlaps ${titleOf(second)}`
      : conflict.eventIds.map(titleOf).join(' overlaps ')
  return `${names}, ${formatTimeRange(conflict.start, conflict.end, timeZone)}`
}

/**
 * The offset of a zone at one instant, in minutes (computed from Intl's wall clock parts, so
 * it follows daylight saving time).
 */
export function zoneOffsetMinutes(instant: Date, timeZone: string): number {
  const parts = zonedParts(instant, timeZone)
  const asUtc = Date.UTC(
    Number(parts.year),
    Number(parts.month) - 1,
    Number(parts.day),
    Number(parts.hour),
    Number(parts.minute),
    Number(parts.second),
  )
  const seconds = Math.floor(instant.getTime() / 1000) * 1000
  return Math.round((asUtc - seconds) / 60000)
}

function offsetText(offsetMinutes: number): string {
  const sign = offsetMinutes < 0 ? '-' : '+'
  const absolute = Math.abs(offsetMinutes)
  const hours = String(Math.floor(absolute / 60)).padStart(2, '0')
  const minutes = String(absolute % 60).padStart(2, '0')
  return `${sign}${hours}:${minutes}`
}

/**
 * Builds the RFC3339 value of a wall clock time (`date` `yyyy-MM-dd`, `time` `HH:mm`) in the
 * given zone, with that zone's offset for the date (so a DST date gets the right offset).
 *
 * Returns null when the time does not exist in that zone (the hour skipped by the spring
 * change): sending an invented instant would create an event at a time the user never chose.
 */
export function zonedDateTimeToRfc3339(
  date: DateKey,
  time: string,
  timeZone: string,
): string | null {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(date) || !/^\d{2}:\d{2}$/.test(time)) {
    return null
  }

  const { year, month, day } = parseDateKey(date)
  const [hour, minute] = time.split(':').map(Number)
  const wallClock = Date.UTC(year, month - 1, day, hour, minute)

  // Two round trips are enough for every real zone: the offset of the guess, then of the guess.
  let offset = zoneOffsetMinutes(new Date(wallClock), timeZone)
  let instant = wallClock - offset * 60000
  offset = zoneOffsetMinutes(new Date(instant), timeZone)
  instant = wallClock - offset * 60000
  offset = zoneOffsetMinutes(new Date(instant), timeZone)

  // A nonexistent local time (the DST gap) does not read back as itself.
  const parts = zonedParts(new Date(wallClock - offset * 60000), timeZone)
  const roundTrip = Date.UTC(
    Number(parts.year),
    Number(parts.month) - 1,
    Number(parts.day),
    Number(parts.hour),
    Number(parts.minute),
  )
  if (roundTrip !== wallClock) {
    return null
  }

  return `${date}T${time}:00${offsetText(offset)}`
}

/** The zone's current offset as a short label, e.g. `GMT+2`. */
export function formatZoneName(iso: string, timeZone: string): string {
  const instant = new Date(iso)
  if (Number.isNaN(instant.getTime())) {
    return timeZone
  }
  return new Intl.DateTimeFormat('en-GB', {
    timeZone: safeZone(timeZone),
    timeZoneName: 'shortOffset',
  })
    .formatToParts(instant)
    .find((part) => part.type === 'timeZoneName')?.value ?? timeZone
}

/**
 * True only for a Google Calendar link. Any other link (including `javascript:` and other
 * hosts) is never turned into an anchor.
 */
export function isGoogleCalendarLink(url: string | null | undefined): url is string {
  if (!url) {
    return false
  }
  return (
    url.startsWith('https://www.google.com/calendar/') || url.startsWith('https://calendar.google.com/')
  )
}

/** True for an event the user declined (it is listed, but never busy). */
export function isDeclined(event: Pick<CalendarEventSummary, 'myResponseStatus'>): boolean {
  return event.myResponseStatus?.toLowerCase() === 'declined'
}

/**
 * The Pill tone of a proposal status (design-tracking.md R-06): proposed waits for approval
 * (warning), approving is in flight (info), created was done by the server (success), rejected
 * is closed without a change (muted) and failed needs a look (danger).
 */
export function proposalStatusTone(
  status: string,
): 'warning' | 'info' | 'success' | 'muted' | 'danger' | 'neutral' {
  switch (status) {
    case 'proposed':
      return 'warning'
    case 'approving':
      return 'info'
    case 'created':
      return 'success'
    case 'rejected':
      return 'muted'
    case 'failed':
      return 'danger'
    default:
      return 'neutral'
  }
}

/**
 * True for a cancelled event. The API already drops them from the view, but a chip is never
 * shown for one even if it arrives (the grid filters on this).
 */
export function isCancelled(event: Pick<CalendarEventSummary, 'status'>): boolean {
  return event.status?.toLowerCase() === 'cancelled'
}
