import { describe, expect, it } from 'vitest'
import {
  CHIP_MIN_HEIGHT,
  CHIP_TIME_MIN_HEIGHT,
  axisHours,
  busyOverlaps,
  calendarGrid,
  clipToDay,
  columnChips,
  conflictBadgeText,
  firstConflictEventId,
  gridAxis,
  gridDates,
  packLanes,
} from '../calendarGrid'
import type { CalendarEventSummary } from '../../services/calendarApi'

const ZONE = 'Europe/Berlin'

function makeEvent(overrides: Partial<CalendarEventSummary> = {}): CalendarEventSummary {
  return {
    id: 'evt1',
    summary: 'Standup',
    location: null,
    start: '2026-03-24T10:00:00+01:00',
    end: '2026-03-24T11:00:00+01:00',
    allDay: false,
    busy: true,
    status: 'confirmed',
    myResponseStatus: 'accepted',
    htmlLink: null,
    conflictIds: [],
    ...overrides,
  }
}

describe('the hour axis', () => {
  it('is 08:00-18:00 by default', () => {
    expect(gridAxis([], ZONE)).toEqual({ start: 480, end: 1080 })
    // An event inside the working day does not move it.
    expect(gridAxis([makeEvent()], ZONE)).toEqual({ start: 480, end: 1080 })
  })

  it('is widened to a 07:30 start and a 19:10 end (whole hours: 07:00 to 20:00)', () => {
    const axis = gridAxis(
      [
        makeEvent({ id: 'early', start: '2026-03-24T07:30:00+01:00', end: '2026-03-24T08:00:00+01:00' }),
        makeEvent({ id: 'late', start: '2026-03-24T18:00:00+01:00', end: '2026-03-24T19:10:00+01:00' }),
      ],
      ZONE,
    )
    expect(axis).toEqual({ start: 7 * 60, end: 20 * 60 })
    expect(axisHours(axis)).toEqual([420, 480, 540, 600, 660, 720, 780, 840, 900, 960, 1020, 1080, 1140, 1200])
  })

  it('is not moved by an all-day event', () => {
    const allDay = makeEvent({
      allDay: true,
      start: '2026-03-24T00:00:00+01:00',
      end: '2026-03-25T00:00:00+01:00',
    })
    expect(gridAxis([allDay], ZONE)).toEqual({ start: 480, end: 1080 })
  })

  it('places a chip by its minutes (top/height) with a 22px minimum height', () => {
    const axis = gridAxis([], ZONE)
    const [chip] = columnChips(
      [makeEvent({ start: '2026-03-24T10:00:00+01:00', end: '2026-03-24T11:00:00+01:00' })],
      '2026-03-24',
      ZONE,
      axis,
    )
    expect(chip.top).toBe(2 * 60) // 10:00 is two hours after 08:00
    expect(chip.height).toBe(60)
    expect(chip.showTime).toBe(true)

    const [short] = columnChips(
      [makeEvent({ id: 'short', start: '2026-03-24T10:00:00+01:00', end: '2026-03-24T10:05:00+01:00' })],
      '2026-03-24',
      ZONE,
      axis,
    )
    expect(short.height).toBe(CHIP_MIN_HEIGHT)
    expect(short.height).toBeLessThan(CHIP_TIME_MIN_HEIGHT)
    expect(short.showTime).toBe(false)
  })
})

describe('overlap packing', () => {
  it('puts two overlapping events on lanes 0 and 1, half width each', () => {
    const axis = gridAxis([], ZONE)
    const chips = columnChips(
      [
        makeEvent({ id: 'a', start: '2026-03-24T10:00:00+01:00', end: '2026-03-24T11:00:00+01:00' }),
        makeEvent({ id: 'b', start: '2026-03-24T10:30:00+01:00', end: '2026-03-24T11:30:00+01:00' }),
      ],
      '2026-03-24',
      ZONE,
      axis,
    )
    expect(chips.map((chip) => [chip.event.id, chip.lane, chip.lanes])).toEqual([
      ['a', 0, 2],
      ['b', 1, 2],
    ])
    expect(chips.map((chip) => chip.width)).toEqual(['50%', '50%'])
    expect(chips.map((chip) => chip.left)).toEqual(['0%', '50%'])
  })

  it('uses 2 lanes for a chain (A overlaps B, B overlaps C, A does not overlap C)', () => {
    const packed = packLanes([
      { id: 'a', start: 10 * 60, end: 11 * 60 },
      { id: 'b', start: 10 * 60 + 30, end: 11 * 60 + 30 },
      { id: 'c', start: 11 * 60 + 15, end: 12 * 60 },
    ])
    expect(packed.map((span) => [span.id, span.lane, span.lanes])).toEqual([
      ['a', 0, 2],
      ['b', 1, 2],
      ['c', 0, 2],
    ])
  })

  it('gives a non-overlapping event the full width', () => {
    const axis = gridAxis([], ZONE)
    const chips = columnChips(
      [
        makeEvent({ id: 'a', start: '2026-03-24T10:00:00+01:00', end: '2026-03-24T11:00:00+01:00' }),
        makeEvent({ id: 'b', start: '2026-03-24T11:00:00+01:00', end: '2026-03-24T12:00:00+01:00' }),
      ],
      '2026-03-24',
      ZONE,
      axis,
    )
    expect(chips.map((chip) => [chip.event.id, chip.lane, chip.lanes, chip.width])).toEqual([
      ['a', 0, 1, '100%'],
      ['b', 0, 1, '100%'],
    ])
  })

  it('starts a new cluster after the overlap ends', () => {
    const packed = packLanes([
      { id: 'a', start: 60, end: 120 },
      { id: 'b', start: 90, end: 150 },
      { id: 'c', start: 200, end: 260 },
    ])
    expect(packed.map((span) => [span.id, span.lane, span.lanes])).toEqual([
      ['a', 0, 2],
      ['b', 1, 2],
      ['c', 0, 1],
    ])
  })
})

describe('midnight crossing', () => {
  it('appears in both day columns, clipped to each day', () => {
    const late = makeEvent({
      id: 'late',
      start: '2026-03-24T23:00:00+01:00',
      end: '2026-03-25T01:00:00+01:00',
    })

    expect(clipToDay(late, '2026-03-24', ZONE)).toEqual({ start: 23 * 60, end: 24 * 60 })
    expect(clipToDay(late, '2026-03-25', ZONE)).toEqual({ start: 0, end: 60 })
    expect(clipToDay(late, '2026-03-26', ZONE)).toBeNull()

    const grid = calendarGrid([late], ['2026-03-24', '2026-03-25'], ZONE)
    const first = grid.columns[0].chips[0]
    const second = grid.columns[1].chips[0]
    expect(first.start).toBe(23 * 60)
    expect(first.end).toBe(24 * 60)
    expect(first.continuation).toBe(false)
    expect(second.start).toBe(0)
    expect(second.end).toBe(60)
    // The second column is the continuation: it began the day before.
    expect(second.continuation).toBe(true)
    // The axis is widened to the late event's end, never pulled back by its continuation.
    expect(grid.axis.end).toBeGreaterThanOrEqual(24 * 60)
  })

  // Mandatory 3 (R-07b): a 23:00-01:00 event does not move the axis start below 08:00.
  it('does not let the continuation of a late event widen the axis start', () => {
    const late = makeEvent({
      id: 'late',
      start: '2026-03-24T23:00:00+01:00',
      end: '2026-03-25T01:00:00+01:00',
    })
    const grid = calendarGrid([late], ['2026-03-24', '2026-03-25'], ZONE)

    // The real event starts at 23:00, so the start is the earliest real start (never 00:00).
    expect(grid.axis.start).toBe(8 * 60)
    // The continuation is drawn at the axis top, with its clipped length (01:00 is above it).
    const second = grid.columns[1].chips[0]
    expect(second.continuation).toBe(true)
    expect(second.top).toBe(0)
    expect(second.clippedAbove).toBe(8 * 60)

    // A genuinely early event does widen it.
    const early = makeEvent({ id: 'early', start: '2026-03-25T06:30:00+01:00', end: '2026-03-25T07:00:00+01:00' })
    expect(gridAxis([late, early], ZONE, ['2026-03-24', '2026-03-25']).start).toBe(6 * 60)
  })
})

describe('the lane cap (R-07b)', () => {
  /** Four overlapping events, so one cluster needs four lanes. */
  const four = [
    makeEvent({ id: 'a', start: '2026-03-24T10:00:00+01:00', end: '2026-03-24T12:00:00+01:00' }),
    makeEvent({ id: 'b', start: '2026-03-24T10:10:00+01:00', end: '2026-03-24T12:00:00+01:00' }),
    makeEvent({ id: 'c', start: '2026-03-24T10:20:00+01:00', end: '2026-03-24T12:00:00+01:00' }),
    makeEvent({ id: 'd', start: '2026-03-24T10:30:00+01:00', end: '2026-03-24T12:00:00+01:00' }),
  ]

  // Mandatory 3: a 4-event cluster in the week view renders 2 lanes with a "+N" chip.
  it('shows 2 lanes and a "+N" chip in the week view', () => {
    const grid = calendarGrid(four, ['2026-03-24'], ZONE, 'week')
    const column = grid.columns[0]

    // One chip lane (half width) and the "+N" chip in the second lane.
    expect(column.chips.map((chip) => chip.event.id)).toEqual(['a'])
    expect(column.chips[0].lanes).toBe(2)
    expect(column.chips[0].width).toBe('50%')
    expect(column.chips[0].left).toBe('0%')

    expect(column.more).toHaveLength(1)
    const more = column.more[0]
    // N is the number of events the column does not show (4 events, 1 shown).
    expect(more.hidden).toBe(3)
    expect(more.label).toBe('3 more events at 10:10')
    expect(more.left).toBe('50%')
    expect(more.width).toBe('50%')
    expect(more.to).toEqual({ path: '/calendar', query: { view: 'day', date: '2026-03-24' } })
  })

  // Mandatory 3: the day view allows 4 lanes.
  it('shows 4 lanes in the day view', () => {
    const grid = calendarGrid(four, ['2026-03-24'], ZONE, 'day')
    const column = grid.columns[0]

    expect(column.more).toEqual([])
    expect(column.chips.map((chip) => [chip.event.id, chip.lane, chip.lanes])).toEqual([
      ['a', 0, 4],
      ['b', 1, 4],
      ['c', 2, 4],
      ['d', 3, 4],
    ])
    expect(column.chips.map((chip) => chip.width)).toEqual(['25%', '25%', '25%', '25%'])
  })

  it('keeps a cluster of 2 lanes as it is in both views', () => {
    const two = four.slice(0, 2)
    expect(calendarGrid(two, ['2026-03-24'], ZONE, 'week').columns[0].more).toEqual([])
    expect(calendarGrid(two, ['2026-03-24'], ZONE, 'day').columns[0].chips).toHaveLength(2)
  })

  it('counts only the events it hides: "+2" for a 3-event cluster in a week', () => {
    const grid = calendarGrid(four.slice(0, 3), ['2026-03-24'], ZONE, 'week')
    const column = grid.columns[0]

    expect(column.chips).toHaveLength(1)
    expect(column.more[0].hidden).toBe(2)
    expect(column.more[0].label).toBe('2 more events at 10:10')
    expect(column.more[0].to.query).toEqual({ view: 'day', date: '2026-03-24' })
  })
})

describe('the grid columns', () => {
  it('is seven days for a week and one for a day', () => {
    expect(gridDates('week', '2026-03-24', '2026-03-23T00:00:00+01:00', ZONE)).toHaveLength(7)
    expect(gridDates('day', '2026-03-24', null, ZONE)).toEqual(['2026-03-24'])
  })

  it('keeps all-day events in the lane and cancelled events out of the grid', () => {
    const grid = calendarGrid(
      [
        makeEvent({ id: 'all', allDay: true, start: '2026-03-24T00:00:00+01:00', end: '2026-03-25T00:00:00+01:00' }),
        makeEvent({ id: 'gone', status: 'cancelled' }),
      ],
      ['2026-03-24'],
      ZONE,
    )
    expect(grid.columns[0].allDay.map((event) => event.id)).toEqual(['all'])
    expect(grid.columns[0].chips).toEqual([])
  })
})

describe('busy overlaps (the conflict badge)', () => {
  it('counts overlapping busy events, never a free one', () => {
    const busy = busyOverlaps([
      makeEvent({ id: 'a', start: '2026-03-24T10:00:00+01:00', end: '2026-03-24T11:00:00+01:00' }),
      makeEvent({ id: 'b', start: '2026-03-24T10:30:00+01:00', end: '2026-03-24T11:30:00+01:00' }),
    ])
    expect(busy).toHaveLength(1)
    expect(busy[0].eventIds).toEqual(['a', 'b'])
    expect(firstConflictEventId(busy)).toBe('a')

    const withFree = busyOverlaps([
      makeEvent({ id: 'a', start: '2026-03-24T10:00:00+01:00', end: '2026-03-24T11:00:00+01:00' }),
      makeEvent({ id: 'free', busy: false, start: '2026-03-24T10:30:00+01:00', end: '2026-03-24T11:30:00+01:00' }),
    ])
    expect(withFree).toEqual([])
  })

  it('writes the badge text and hides it at zero', () => {
    expect(conflictBadgeText(0, 'week')).toBeNull()
    expect(conflictBadgeText(1, 'week')).toBe('⚠ 1 conflict this week')
    expect(conflictBadgeText(2, 'day')).toBe('⚠ 2 conflicts today')
  })
})
