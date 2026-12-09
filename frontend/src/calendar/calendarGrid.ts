/**
 * Pure layout logic of the Calendar time grid (design-tracking.md R-04, image 5).
 *
 * The grid places events by their wall clock in the time zone the API reported for the
 * window (never the browser zone):
 *
 * - the hour axis is 08:00-18:00 by default, widened to the earliest start and the latest
 *   end of the loaded timed events (whole hours); the continuation of an event that started on
 *   a previous day never widens the start (it is clipped at the axis top, with an "↑");
 * - one column per day (seven for a week, one for a day); an event that crosses midnight is
 *   clipped to each day it touches, so it appears in both columns;
 * - overlapping events of a column are packed side by side: overlapping events form a
 *   cluster, every event takes the first free lane of its cluster, and the width is
 *   1/lanes of the cluster's widest overlap count. A week column shows at most 2 lanes and a
 *   day column at most 4: a wider cluster keeps its first lanes and puts a "+N" chip in the
 *   last one, which links to the day view (where every event is shown).
 *
 * 1px per minute. Every text (titles) is data: this module never interprets it.
 */

import type { CalendarEventSummary } from '../services/calendarApi'
import {
  addDays,
  dateInZone,
  isCancelled,
  isDeclined,
  minutesInZone,
  weekDays,
  type DateKey,
} from './calendarView'

/** The default working-day axis: 08:00-18:00. */
export const DEFAULT_AXIS_START = 8 * 60
export const DEFAULT_AXIS_END = 18 * 60

/** One pixel per minute of the axis. */
export const PX_PER_MINUTE = 1

/** The smallest chip height (a 10-minute event still shows its title). */
export const CHIP_MIN_HEIGHT = 22

/** A chip shows its time range from this height (two lines fit). */
export const CHIP_TIME_MIN_HEIGHT = 40

/** The hour axis, in minutes from midnight. */
export interface GridAxis {
  start: number
  end: number
}

/** The most lanes a column shows: 2 in a week (narrow), 4 in a day (one wide column). */
export const MAX_LANES_WEEK = 2
export const MAX_LANES_DAY = 4

/** One chip: an event clipped to one day column. */
export interface GridChip {
  event: CalendarEventSummary
  /** The day column it belongs to (`yyyy-MM-dd`). */
  date: DateKey
  /** The clipped start of the event in that day, in minutes from midnight. */
  start: number
  /** The clipped end (at most 24:00 = 1440). */
  end: number
  top: number
  height: number
  /** The lane (0-based) and the lane count of its overlap cluster. */
  lane: number
  lanes: number
  /** The chip's left offset and width, as CSS percentages of the column. */
  left: string
  width: string
  /** True when the chip is high enough to show its time range. */
  showTime: boolean
  /** True for a free (transparent) event, false for a busy one. */
  free: boolean
  /** True for a declined event. */
  declined: boolean
  /** True when the event started on a previous day: its top is clipped at the axis start. */
  continuation: boolean
  /** The first minutes of the clipped span that fall above the axis start (cut off). */
  clippedAbove: number
}

/** A chip that stands for the events a column could not show: "+N" → the day view. */
export interface GridMoreChip {
  kind: 'more'
  date: DateKey
  /** How many events of the cluster are hidden. */
  hidden: number
  /** The start of the first hidden event (minutes from midnight), for its label. */
  start: number
  top: number
  height: number
  lane: number
  lanes: number
  left: string
  width: string
  /** The accessible name: "N more events at HH:mm". */
  label: string
  /** Where it links: the day view of its date. */
  to: { path: string; query: Record<string, string> }
}

/** One column of the grid: a day, its all-day events, its chips and its "+N" chips. */
export interface GridColumn {
  date: DateKey
  allDay: CalendarEventSummary[]
  chips: GridChip[]
  more: GridMoreChip[]
}

/** The whole grid of one window. */
export interface CalendarGrid {
  axis: GridAxis
  columns: GridColumn[]
  /** The height of one column's axis area, in px. */
  height: number
  /** The hour labels of the axis (`480`, `540`, ... minutes from midnight). */
  hours: number[]
}

/** The events a grid shows: cancelled ones are never drawn. */
export function visibleEvents(events: CalendarEventSummary[]): CalendarEventSummary[] {
  return events.filter((event) => !isCancelled(event))
}

/**
 * The hour axis: 08:00-18:00 by default, widened to the whole hour of the earliest start and
 * the latest end of the timed events (07:30 starts at 07:00, 19:10 ends at 20:00). A window
 * with nothing timed keeps the default. All-day events do not move the axis.
 *
 * When `dates` is given, each event is clipped to each day first, so an event crossing
 * midnight appears in both days it touches instead of being read as an end before its start.
 * Only the first part of an event (the day it starts on) can widen the start: the
 * continuation of an event that began the day before is clipped at the axis top instead, so a
 * 23:00-01:00 event never drags the axis back to 00:00.
 */
export function gridAxis(
  events: CalendarEventSummary[],
  timeZone: string,
  dates: DateKey[] = [],
): GridAxis {
  let start = DEFAULT_AXIS_START
  let end = DEFAULT_AXIS_END
  for (const span of timedSpans(events, timeZone, dates)) {
    if (!span.continuation) {
      start = Math.min(start, Math.floor(span.start / 60) * 60)
    }
    // An end exactly on the hour stays there; a later one rounds up to the next hour.
    end = Math.max(end, span.end % 60 === 0 ? span.end : Math.floor(span.end / 60) * 60 + 60)
  }
  return { start, end: Math.max(end, start + 60) }
}

/** The spans of the timed events: clipped per day when dates are given, else as they are. */
function timedSpans(
  events: CalendarEventSummary[],
  timeZone: string,
  dates: DateKey[],
): { start: number; end: number; continuation: boolean }[] {
  const timed = visibleEvents(events).filter((event) => !event.allDay)
  if (dates.length === 0) {
    return timed
      .map((event) => {
        const start = minutesInZone(event.start, timeZone)
        const end = minutesInZone(event.end, timeZone)
        if (start === null || end === null) {
          return null
        }
        // An end before its start crosses midnight: it runs to the end of the day.
        return { start, end: end <= start ? 24 * 60 : end, continuation: false }
      })
      .filter((span): span is { start: number; end: number; continuation: boolean } => span !== null)
  }
  return dates.flatMap((date) =>
    timed
      .map((event) => {
        const span = clipToDay(event, date, timeZone)
        if (span === null) {
          return null
        }
        // The part shown after the day it started on is a continuation (it began earlier).
        return { ...span, continuation: dateInZone(event.start, timeZone) < date }
      })
      .filter((span): span is { start: number; end: number; continuation: boolean } => span !== null),
  )
}

/** The whole hours of an axis, for the labels. */
export function axisHours(axis: GridAxis): number[] {
  const hours: number[] = []
  for (let hour = Math.ceil(axis.start / 60); hour <= Math.floor(axis.end / 60); hour++) {
    hours.push(hour * 60)
  }
  return hours
}

/** The top of a minute in the axis, in px (clamped to the axis). */
export function topFor(minutes: number, axis: GridAxis): number {
  return Math.max(0, (minutes - axis.start) * PX_PER_MINUTE)
}

/** The height of a span in the axis, in px (at least CHIP_MIN_HEIGHT). */
export function heightFor(start: number, end: number): number {
  return Math.max(CHIP_MIN_HEIGHT, (end - start) * PX_PER_MINUTE)
}

/**
 * The part of an event that falls in one day (minutes from midnight), or null when it does
 * not touch it. The event's own window is read in the zone; a day is 00:00-24:00, so an
 * event crossing midnight is clipped in each of its columns.
 */
export function clipToDay(
  event: CalendarEventSummary,
  date: DateKey,
  timeZone: string,
): { start: number; end: number } | null {
  const startDay = dateInZone(event.start, timeZone)
  const endDay = dateInZone(event.end, timeZone)
  if (startDay === '' || endDay === '' || date < startDay || date > endDay) {
    return null
  }

  const start = date === startDay ? (minutesInZone(event.start, timeZone) ?? 0) : 0
  const end = date === endDay ? (minutesInZone(event.end, timeZone) ?? 0) : 24 * 60

  // An event ending exactly at midnight does not run into the next day.
  if (date === endDay && date !== startDay && end === 0) {
    return null
  }
  // A same-day event ending at or before its start (bad data) still gets one minute.
  return { start, end: Math.max(end, start + 1) }
}

/**
 * Packs the spans of one column into lanes: a span takes the first lane whose last span
 * ended at or before its start; a cluster is a run of spans that overlap transitively
 * (A overlaps B, B overlaps C: one cluster of 2 lanes, even when A and C do not overlap).
 * Every span of a cluster gets the same lane count.
 */
export function packLanes<T extends { start: number; end: number }>(
  spans: T[],
): (T & { lane: number; lanes: number })[] {
  const ordered = [...spans].sort((left, right) =>
    left.start !== right.start ? left.start - right.start : left.end - right.end,
  )
  const packed: (T & { lane: number; lanes: number })[] = []

  // The open cluster: its spans (with their lane) and the last end of each lane.
  let cluster: (T & { lane: number })[] = []
  let laneEnds: number[] = []
  let clusterEnd = Number.NEGATIVE_INFINITY

  function closeCluster(): void {
    const lanes = Math.max(1, laneEnds.length)
    for (const span of cluster) {
      packed.push({ ...span, lanes } as T & { lane: number; lanes: number })
    }
    cluster = []
    laneEnds = []
    clusterEnd = Number.NEGATIVE_INFINITY
  }

  for (const span of ordered) {
    if (span.start >= clusterEnd) {
      closeCluster()
    }
    let lane = laneEnds.findIndex((end) => end <= span.start)
    if (lane === -1) {
      lane = laneEnds.length
      laneEnds.push(span.end)
    } else {
      laneEnds[lane] = span.end
    }
    cluster.push({ ...span, lane } as T & { lane: number })
    clusterEnd = Math.max(clusterEnd, span.end)
  }
  closeCluster()

  // The result is ordered by start (the packing order), which is the natural order of a column.
  return packed
}

/** `HH:mm` of minutes from midnight (24h, never the browser locale). */
export function clockText(minutes: number): string {
  const wrapped = ((minutes % 1440) + 1440) % 1440
  return `${String(Math.floor(wrapped / 60)).padStart(2, '0')}:${String(wrapped % 60).padStart(2, '0')}`
}

/** The most lanes a column shows: the mode's cap (2 in a week, 4 in a day). */
export function maxLanes(mode: 'day' | 'week'): number {
  return mode === 'week' ? MAX_LANES_WEEK : MAX_LANES_DAY
}

/** The link of a "+N" chip: the day view of its date (`view=day&date=...`). */
export function dayViewLink(date: DateKey): { path: string; query: Record<string, string> } {
  return { path: '/calendar', query: { view: 'day', date } }
}

/**
 * The chips of one day column, clipped and packed. Each chip knows whether it is the
 * continuation of an event that started on a previous day (it is drawn from the axis top,
 * with an "↑") and how much of it was cut off above the axis.
 */
export function columnChips(
  events: CalendarEventSummary[],
  date: DateKey,
  timeZone: string,
  axis: GridAxis,
): GridChip[] {
  const spans = visibleEvents(events)
    .filter((event) => !event.allDay)
    .map((event) => ({ event, clipped: clipToDay(event, date, timeZone) }))
    .filter((entry): entry is { event: CalendarEventSummary; clipped: { start: number; end: number } } =>
      entry.clipped !== null,
    )
    .map((entry) => ({
      event: entry.event,
      ...entry.clipped,
      continuation: dateInZone(entry.event.start, timeZone) < date,
    }))

  return packLanes(spans).map((packed) => {
    const top = topFor(packed.start, axis)
    // The part above the axis start is cut off (a continuation of a late event, a very
    // early event): the chip starts at the axis top and says so.
    const visibleEnd = Math.max(packed.end, axis.start + 1)
    const height = Math.max(
      CHIP_MIN_HEIGHT,
      (visibleEnd - Math.max(packed.start, axis.start)) * PX_PER_MINUTE,
    )
    return {
      event: packed.event,
      date,
      start: packed.start,
      end: packed.end,
      top,
      height,
      lane: packed.lane,
      lanes: packed.lanes,
      left: `${(packed.lane / packed.lanes) * 100}%`,
      width: `${100 / packed.lanes}%`,
      showTime: height >= CHIP_TIME_MIN_HEIGHT,
      free: !packed.event.busy,
      declined: isDeclined(packed.event),
      continuation: packed.continuation,
      clippedAbove: Math.max(0, axis.start - packed.start),
    }
  })
}

/**
 * Caps a column's packed chips to the mode's lane count. When a cluster needs more lanes
 * than the cap, its chips in the first lanes are kept at half width and the last lane gets
 * one "+N" chip (N = the hidden events) that links to the day view of the column.
 */
export function capLanes(chips: GridChip[], mode: 'day' | 'week'): {
  chips: GridChip[]
  more: GridMoreChip[]
} {
  const cap = maxLanes(mode)
  const kept: GridChip[] = []
  const more: GridMoreChip[] = []

  // One run of chips per cluster: a cluster is a maximal run of the same lane count that
  // overlaps (the chips are ordered by start).
  let index = 0
  while (index < chips.length) {
    const lanes = chips[index].lanes
    let last = index
    while (last + 1 < chips.length && chips[last + 1].lanes === lanes && chips[last + 1].start < chips[last].end) {
      last++
    }
    const cluster = chips.slice(index, last + 1)
    index = last + 1

    if (lanes <= cap) {
      kept.push(...cluster)
      continue
    }

    // The first lanes stay, at the cap's width; the last lane holds the "+N" chip.
    const visibleLanes = cap - 1
    const shown = cluster.filter((chip) => chip.lane < visibleLanes)
    const hidden = cluster
      .filter((chip) => chip.lane >= visibleLanes)
      .sort((left, right) => left.start - right.start)
    kept.push(
      ...shown.map((chip) => ({
        ...chip,
        lanes: cap,
        left: `${(chip.lane / cap) * 100}%`,
        width: `${100 / cap}%`,
      })),
    )
    if (hidden.length > 0) {
      const start = hidden[0].start
      const top = Math.min(...hidden.map((chip) => chip.top))
      const height = Math.max(...hidden.map((chip) => chip.height))
      more.push({
        kind: 'more',
        date: hidden[0].date,
        hidden: hidden.length,
        start,
        top,
        height,
        lane: visibleLanes,
        lanes: cap,
        left: `${(visibleLanes / cap) * 100}%`,
        width: `${100 / cap}%`,
        label: `${hidden.length} more event${hidden.length === 1 ? '' : 's'} at ${clockText(start)}`,
        to: dayViewLink(hidden[0].date),
      })
    }
  }
  return { chips: kept, more }
}

/** The all-day events of one day, in order. */
export function allDayOf(events: CalendarEventSummary[], date: DateKey, timeZone: string): CalendarEventSummary[] {
  return visibleEvents(events)
    .filter((event) => event.allDay && touchesDay(event, date, timeZone))
    .sort((left, right) => Date.parse(left.start) - Date.parse(right.start) || left.id.localeCompare(right.id))
}

/** True when an all-day event covers a day (its start day, up to its end day). */
function touchesDay(event: CalendarEventSummary, date: DateKey, timeZone: string): boolean {
  const startDay = dateInZone(event.start, timeZone)
  const endDay = dateInZone(event.end, timeZone)
  if (startDay === '' || endDay === '') {
    return false
  }
  return date >= startDay && date <= endDay
}

/**
 * The whole grid of a window: the axis from every timed event, then each day's all-day
 * lane, its packed chips capped to the mode's lanes and its "+N" chips. `dates` is the shown
 * range (the seven days of a week, or one day).
 */
export function calendarGrid(
  events: CalendarEventSummary[],
  dates: DateKey[],
  timeZone: string,
  mode: 'day' | 'week' = 'week',
): CalendarGrid {
  const axis = gridAxis(events, timeZone, dates)
  return {
    axis,
    columns: dates.map((date) => {
      const capped = capLanes(columnChips(events, date, timeZone, axis), mode)
      return {
        date,
        allDay: allDayOf(events, date, timeZone),
        chips: capped.chips,
        more: capped.more,
      }
    }),
    height: Math.max(0, axis.end - axis.start) * PX_PER_MINUTE,
    hours: axisHours(axis),
  }
}

/** The seven days of a week response, or one day, without any zone guess. */
export function gridDates(mode: 'day' | 'week', date: DateKey, fromIso: string | null, timeZone: string): DateKey[] {
  if (mode === 'week') {
    return fromIso ? weekDays(fromIso, timeZone) : Array.from({ length: 7 }, (_, index) => addDays(date, index))
  }
  return [date]
}

/** One busy overlap, for the conflict badge: the two event ids and the overlap window. */
export interface BusyOverlap {
  eventIds: string[]
  start: string
  end: string
}

/**
 * The overlapping busy events of the loaded range, computed from the events themselves
 * (all-day events and free/transparent events excluded, declined ones never busy). Each pair
 * is listed once, with its overlap window.
 */
export function busyOverlaps(events: CalendarEventSummary[]): BusyOverlap[] {
  const timed = visibleEvents(events)
    .filter((event) => !event.allDay && event.busy && !isDeclined(event))
    .map((event) => ({
      id: event.id,
      start: Date.parse(event.start),
      end: Date.parse(event.end),
    }))
    .filter((entry) => !Number.isNaN(entry.start) && !Number.isNaN(entry.end) && entry.end > entry.start)
    .sort((left, right) => left.start - right.start || left.id.localeCompare(right.id))

  const overlaps: BusyOverlap[] = []
  for (let index = 0; index < timed.length; index++) {
    for (let other = index + 1; other < timed.length; other++) {
      const first = timed[index]
      const second = timed[other]
      if (second.start >= first.end) {
        break
      }
      const start = Math.max(first.start, second.start)
      const end = Math.min(first.end, second.end)
      if (end > start) {
        overlaps.push({
          eventIds: [first.id, second.id],
          start: new Date(start).toISOString(),
          end: new Date(end).toISOString(),
        })
      }
    }
  }
  return overlaps
}

/** The conflict badge text: `⚠ 1 conflict this week`, `⚠ 2 conflicts today`, or null. */
export function conflictBadgeText(count: number, mode: 'day' | 'week'): string | null {
  if (count <= 0) {
    return null
  }
  return `⚠ ${count} conflict${count === 1 ? '' : 's'} ${mode === 'week' ? 'this week' : 'today'}`
}

/** The id of the first event of the first conflict (the chip the badge focuses). */
export function firstConflictEventId(overlaps: BusyOverlap[]): string | null {
  return overlaps[0]?.eventIds[0] ?? null
}

/** The date of a day number in the shown week (for the header's today circle). */
export function isToday(date: DateKey, today: DateKey | null): boolean {
  return today !== null && date === today
}
