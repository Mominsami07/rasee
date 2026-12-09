import { describe, expect, it } from 'vitest'
import {
  addDays,
  conflictText,
  dateInZone,
  dayHeading,
  eventTitle,
  eventsOfDay,
  formatDayLabel,
  formatShortDayLabel,
  formatTime,
  formatTimeRange,
  formatZoneName,
  isCancelled,
  isDeclined,
  isGoogleCalendarLink,
  minutesInZone,
  mondayOf,
  monthYearLabel,
  sortDayEvents,
  weekDays,
  zonedDateTimeToRfc3339,
} from '../calendarView'
import type { CalendarEventSummary } from '../../services/calendarApi'

function makeEvent(overrides: Partial<CalendarEventSummary> = {}): CalendarEventSummary {
  return {
    id: 'evt1',
    summary: 'Standup',
    location: null,
    start: '2026-03-29T10:00:00+02:00',
    end: '2026-03-29T10:30:00+02:00',
    allDay: false,
    busy: true,
    status: 'confirmed',
    myResponseStatus: 'accepted',
    htmlLink: null,
    conflictIds: [],
    ...overrides,
  }
}

describe('calendar date helpers', () => {
  it('adds days across a month boundary', () => {
    expect(addDays('2026-03-31', 1)).toBe('2026-04-01')
    expect(addDays('2026-01-01', -1)).toBe('2025-12-31')
  })

  it('finds the Monday of a week (Sunday belongs to the week before)', () => {
    expect(mondayOf('2026-03-25')).toBe('2026-03-23') // Wednesday
    expect(mondayOf('2026-03-23')).toBe('2026-03-23') // Monday
    expect(mondayOf('2026-03-29')).toBe('2026-03-23') // Sunday
  })

  it('reads a date in the given zone, not the browser zone', () => {
    // 23:30 UTC on the 28th is already the 29th in Berlin.
    expect(dateInZone('2026-03-28T23:30:00Z', 'Europe/Berlin')).toBe('2026-03-29')
    expect(dateInZone('2026-03-28T23:30:00Z', 'UTC')).toBe('2026-03-28')
  })

  it('lists the seven days of a week window from the response `from`', () => {
    expect(weekDays('2026-03-29T00:00:00+01:00', 'Europe/Berlin')).toEqual([
      '2026-03-29',
      '2026-03-30',
      '2026-03-31',
      '2026-04-01',
      '2026-04-02',
      '2026-04-03',
      '2026-04-04',
    ])
  })

  it('falls back to UTC for an unknown zone instead of throwing', () => {
    expect(() => dateInZone('2026-03-29T10:00:00Z', 'Not/AZone')).not.toThrow()
    expect(dateInZone('2026-03-29T10:00:00Z', 'Not/AZone')).toBe('2026-03-29')
  })
})

describe('calendar formatting', () => {
  it('formats times in the response zone', () => {
    expect(formatTime('2026-03-29T10:00:00+02:00', 'Europe/Berlin')).toBe('10:00')
    expect(formatTimeRange('2026-03-29T10:00:00+02:00', '2026-03-29T10:30:00+02:00', 'Europe/Berlin')).toBe(
      '10:00-10:30',
    )
    // The same instant in Tokyo is 17:00.
    expect(formatTime('2026-03-29T10:00:00+02:00', 'Asia/Tokyo')).toBe('17:00')
  })

  it('formats day labels', () => {
    expect(formatDayLabel('2026-03-29')).toBe('Sunday, 29 March 2026')
    expect(formatShortDayLabel('2026-03-30')).toBe('Mon 30')
  })

  it('names the zone offset at the shown instant', () => {
    expect(formatZoneName('2026-03-29T10:00:00+02:00', 'Europe/Berlin')).toBe('GMT+2')
    expect(formatZoneName('2026-01-15T10:00:00+01:00', 'Europe/Berlin')).toBe('GMT+1')
  })
})

describe('calendar event helpers', () => {
  it('sorts all-day events first, then timed events by start', () => {
    const late = makeEvent({ id: 'late', start: '2026-03-29T15:00:00+02:00', end: '2026-03-29T16:00:00+02:00' })
    const early = makeEvent({ id: 'early', start: '2026-03-29T08:00:00+02:00', end: '2026-03-29T09:00:00+02:00' })
    const allDay = makeEvent({ id: 'all', allDay: true, start: '2026-03-29T00:00:00+01:00', end: '2026-03-30T00:00:00+02:00' })

    expect(sortDayEvents([late, allDay, early]).map((event) => event.id)).toEqual(['all', 'early', 'late'])
  })

  it('groups the events of the week by day in the zone', () => {
    const events = [
      makeEvent({ id: 'a', start: '2026-03-29T23:30:00+02:00', end: '2026-03-30T00:30:00+02:00' }),
      makeEvent({ id: 'b', start: '2026-03-30T09:00:00+02:00', end: '2026-03-30T10:00:00+02:00' }),
    ]

    expect(eventsOfDay(events, '2026-03-29', 'Europe/Berlin').map((event) => event.id)).toEqual(['a'])
    expect(eventsOfDay(events, '2026-03-30', 'Europe/Berlin').map((event) => event.id)).toEqual(['b'])
  })

  it('never shows an empty title', () => {
    expect(eventTitle(makeEvent({ summary: '  ' }))).toBe('(no title)')
    expect(eventTitle(makeEvent({ summary: 'Standup' }))).toBe('Standup')
  })

  it('writes a conflict as a sentence with the overlap interval', () => {
    const events = [
      makeEvent({ id: 'a', summary: 'A' }),
      makeEvent({ id: 'b', summary: 'B' }),
    ]
    expect(
      conflictText(
        { eventIds: ['a', 'b'], start: '2026-03-29T10:00:00+02:00', end: '2026-03-29T10:30:00+02:00' },
        events,
        'Europe/Berlin',
      ),
    ).toBe('A overlaps B, 10:00-10:30')
  })

  it('marks a declined event', () => {
    expect(isDeclined(makeEvent({ myResponseStatus: 'declined' }))).toBe(true)
    expect(isDeclined(makeEvent({ myResponseStatus: 'accepted' }))).toBe(false)
    expect(isDeclined(makeEvent({ myResponseStatus: null }))).toBe(false)
  })

  it('marks a cancelled event', () => {
    expect(isCancelled(makeEvent({ status: 'cancelled' }))).toBe(true)
    expect(isCancelled(makeEvent({ status: 'confirmed' }))).toBe(false)
  })

  it('reads the wall clock minutes of an instant in a zone', () => {
    expect(minutesInZone('2026-03-29T10:00:00+02:00', 'Europe/Berlin')).toBe(600)
    // The same instant in Tokyo is 17:00.
    expect(minutesInZone('2026-03-29T10:00:00+02:00', 'Asia/Tokyo')).toBe(17 * 60)
    expect(minutesInZone('not a date', 'Europe/Berlin')).toBeNull()
  })

  it('heads a day with its short weekday and number', () => {
    expect(dayHeading('2026-03-30')).toEqual({ weekday: 'Mon', day: 30 })
    expect(monthYearLabel('2026-03-30')).toBe('March 2026')
  })

  it.each([
    ['https://www.google.com/calendar/event?eid=1', true],
    ['https://calendar.google.com/calendar/r/eventedit?eid=1', true],
    ['javascript:alert(1)', false],
    ['https://evil.example/calendar/event', false],
    ['http://www.google.com/calendar/event?eid=1', false],
    [null, false],
    ['', false],
  ])('link %s is allowed: %s', (url, allowed) => {
    expect(isGoogleCalendarLink(url)).toBe(allowed)
  })
})

describe('zonedDateTimeToRfc3339', () => {
  it('builds the offset of a normal date', () => {
    expect(zonedDateTimeToRfc3339('2026-06-15', '10:00', 'Europe/Berlin')).toBe(
      '2026-06-15T10:00:00+02:00',
    )
    expect(zonedDateTimeToRfc3339('2026-01-15', '10:00', 'Europe/Berlin')).toBe(
      '2026-01-15T10:00:00+01:00',
    )
  })

  it('uses the offset of the date around the DST change (Europe/Berlin, 2026-03-29)', () => {
    // Before 02:00 local: still +01:00.
    expect(zonedDateTimeToRfc3339('2026-03-29', '01:00', 'Europe/Berlin')).toBe(
      '2026-03-29T01:00:00+01:00',
    )
    // After the spring change: +02:00.
    expect(zonedDateTimeToRfc3339('2026-03-29', '10:00', 'Europe/Berlin')).toBe(
      '2026-03-29T10:00:00+02:00',
    )
    // The autumn change (2026-10-25): before it +02:00, after it +01:00.
    expect(zonedDateTimeToRfc3339('2026-10-25', '01:00', 'Europe/Berlin')).toBe(
      '2026-10-25T01:00:00+02:00',
    )
    expect(zonedDateTimeToRfc3339('2026-10-25', '10:00', 'Europe/Berlin')).toBe(
      '2026-10-25T10:00:00+01:00',
    )
  })

  it('agrees with the offset of the day-long window around the DST change', () => {
    // The DST day is 23 hours: 00:00 (+01:00) to next midnight (+02:00).
    const midnight = zonedDateTimeToRfc3339('2026-03-29', '00:00', 'Europe/Berlin')
    const afterChange = zonedDateTimeToRfc3339('2026-03-29', '12:00', 'Europe/Berlin')
    expect(midnight).toBe('2026-03-29T00:00:00+01:00')
    expect(afterChange).toBe('2026-03-29T12:00:00+02:00')
  })

  it('refuses the hour skipped by the spring change', () => {
    // 02:30 does not exist on 2026-03-29 in Berlin.
    expect(zonedDateTimeToRfc3339('2026-03-29', '02:30', 'Europe/Berlin')).toBeNull()
  })

  it('rejects a malformed date or time', () => {
    expect(zonedDateTimeToRfc3339('29.03.2026', '10:00', 'Europe/Berlin')).toBeNull()
    expect(zonedDateTimeToRfc3339('2026-03-29', '10', 'Europe/Berlin')).toBeNull()
  })
})
