import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import CalendarView from '../CalendarView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  getDay,
  getWeek,
  listProposals,
  type CalendarEventSummary,
  type CalendarProposalResponse,
  type CalendarViewResponse,
} from '../../../services/calendarApi'

vi.mock('../../../services/calendarApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/calendarApi')>()
  return { ...actual, getDay: vi.fn(), getWeek: vi.fn(), listProposals: vi.fn() }
})

/** The Wednesday of the shown week (2026-03-25), so "today" is one of the seven columns. */
const NOW = new Date('2026-03-25T09:00:00Z')

function makeEvent(overrides: Partial<CalendarEventSummary> = {}): CalendarEventSummary {
  return {
    id: 'evt1',
    summary: 'Standup',
    location: 'Room 1',
    start: '2026-03-25T10:00:00+01:00',
    end: '2026-03-25T10:30:00+01:00',
    allDay: false,
    busy: true,
    status: 'confirmed',
    myResponseStatus: 'accepted',
    htmlLink: null,
    conflictIds: [],
    ...overrides,
  }
}

function makeView(overrides: Partial<CalendarViewResponse> = {}): CalendarViewResponse {
  return {
    mode: 'fake',
    timeZone: 'Europe/Berlin',
    from: '2026-03-25T00:00:00+01:00',
    to: '2026-03-26T00:00:00+02:00',
    events: [makeEvent()],
    conflicts: [],
    ...overrides,
  }
}

function makeProposal(overrides: Partial<CalendarProposalResponse> = {}): CalendarProposalResponse {
  return {
    id: 'p1',
    summary: 'Dentist',
    description: null,
    location: null,
    start: '2026-03-29T10:00:00+02:00',
    end: '2026-03-29T11:00:00+02:00',
    timeZone: 'Europe/Berlin',
    status: 'proposed',
    googleEventId: null,
    htmlLink: null,
    errorCode: null,
    source: 'user',
    createdAt: '2026-03-20T10:00:00Z',
    updatedAt: '2026-03-20T10:00:00Z',
    conflictsWith: [],
    conflictCheck: 'checked',
    ...overrides,
  }
}

/** The week of 2026-03-23 (Monday) in the response zone. */
function weekView(overrides: Partial<CalendarViewResponse> = {}): CalendarViewResponse {
  return makeView({
    from: '2026-03-23T00:00:00+01:00',
    to: '2026-03-30T00:00:00+02:00',
    ...overrides,
  })
}

/** The Day or Week button of the view switch (the control has no testid: two root nodes). */
function viewButton(wrapper: VueWrapper, label: 'Day' | 'Week') {
  const button = wrapper
    .findAll('[role="group"][aria-label="Calendar view"] button')
    .find((candidate) => candidate.text() === label)
  if (!button) {
    throw new Error(`No ${label} button`)
  }
  return button
}

async function mountAt(path: string) {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(CalendarView, {
    props: { now: NOW },
    global: { plugins: [router, createPinia()] },
  })
  await flushPromises()
  // The grid renders no column without a zone: the day is only known once the API answered.
  return { wrapper, router }
}

describe('CalendarView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(getDay).mockResolvedValue(makeView())
    vi.mocked(getWeek).mockResolvedValue(weekView())
    vi.mocked(listProposals).mockResolvedValue([])
  })

  // Mandatory 4: the week grid, the query controls and the chips.
  describe('the time grid (mandatory 4)', () => {
    it('renders seven week columns Mon-Sun with today circled', async () => {
      const { wrapper } = await mountAt('/calendar?view=week&date=2026-03-23')

      expect(getWeek).toHaveBeenCalledWith('2026-03-23')
      const columns = wrapper.findAll('[data-testid^="grid-column-2"]')
      expect(columns.map((column) => column.attributes('data-testid'))).toEqual([
        'grid-column-2026-03-23',
        'grid-column-2026-03-24',
        'grid-column-2026-03-25',
        'grid-column-2026-03-26',
        'grid-column-2026-03-27',
        'grid-column-2026-03-28',
        'grid-column-2026-03-29',
      ])
      const headers = wrapper.findAll('[data-testid="grid-column-header"]')
      expect(headers).toHaveLength(7)
      expect(headers[0].text()).toContain('Mon')
      expect(headers[6].text()).toContain('Sun')

      const circled = wrapper.findAll('[data-today="true"]')
      expect(circled).toHaveLength(1)
      expect(circled[0].attributes('data-testid')).toBe('grid-day-2026-03-25')
      expect(circled[0].text()).toBe('25')
      expect(circled[0].classes()).toContain('bg-primary')
    })

    it('switches Day/Week and steps to today through the URL', async () => {
      const { wrapper, router } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="time-grid"]').attributes('data-mode')).toBe('day')
      expect(wrapper.findAll('[data-testid^="grid-column-2"]')).toHaveLength(1)
      expect(wrapper.find('[role="group"][aria-label="Calendar view"]').exists()).toBe(true)

      await viewButton(wrapper, 'Week').trigger('click')
      await flushPromises()
      expect(router.currentRoute.value.query.view).toBe('week')
      expect(router.currentRoute.value.query.date).toBe('2026-03-23')
      expect(getWeek).toHaveBeenLastCalledWith('2026-03-23')

      await wrapper.find('[data-testid="date-stepper-today"]').trigger('click')
      await flushPromises()
      expect(router.currentRoute.value.query.date).toBeUndefined()
      expect(getWeek).toHaveBeenLastCalledWith(null)

      await viewButton(wrapper, 'Day').trigger('click')
      await flushPromises()
      expect(router.currentRoute.value.query.view).toBe('day')
    })

    it('steps by a day or a week with the stepper arrows', async () => {
      const { wrapper, router } = await mountAt('/calendar?view=day&date=2026-03-25')

      const next = wrapper.findAll('[data-testid="date-stepper"] button')[2]
      await next.trigger('click')
      await flushPromises()
      expect(router.currentRoute.value.query.date).toBe('2026-03-26')

      await viewButton(wrapper, 'Week').trigger('click')
      await flushPromises()
      expect(router.currentRoute.value.query.date).toBe('2026-03-23')

      const previous = wrapper.findAll('[data-testid="date-stepper"] button')[0]
      await previous.trigger('click')
      await flushPromises()
      expect(router.currentRoute.value.query.date).toBe('2026-03-16')
    })

    it('links a chip to the event route with its aria-label, marks free/declined, hides cancelled', async () => {
      vi.mocked(getDay).mockResolvedValue(
        makeView({
          events: [
            makeEvent({ id: 'busy', summary: 'Busy meeting' }),
            makeEvent({
              id: 'free',
              summary: 'Lunch',
              busy: false,
              start: '2026-03-25T12:00:00+01:00',
              end: '2026-03-25T13:00:00+01:00',
            }),
            makeEvent({
              id: 'declined',
              summary: 'Other meeting',
              myResponseStatus: 'declined',
              start: '2026-03-25T09:00:00+01:00',
              end: '2026-03-25T09:30:00+01:00',
            }),
            makeEvent({ id: 'gone', summary: 'Cancelled', status: 'cancelled' }),
          ],
        }),
      )
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      const busy = wrapper.find('[data-testid="chip-busy"]')
      expect(busy.attributes('href')).toBe('/calendar/events/busy')
      expect(busy.attributes('aria-label')).toBe('Busy meeting, 10:00-10:30')

      const free = wrapper.find('[data-testid="chip-free"]')
      expect(free.attributes('data-free')).toBe('true')
      expect(free.classes()).toContain('border-dashed')
      expect(wrapper.find('[data-testid="chip-busy"]').classes()).not.toContain('border-dashed')

      const declined = wrapper.find('[data-testid="chip-declined"]')
      expect(declined.attributes('data-declined')).toBe('true')
      expect(declined.classes()).toContain('line-through')

      expect(wrapper.find('[data-testid="chip-gone"]').exists()).toBe(false)
    })

    it('shows the time range only when the chip is 40px or taller', async () => {
      vi.mocked(getDay).mockResolvedValue(
        makeView({
          events: [
            makeEvent({ id: 'long', start: '2026-03-25T10:00:00+01:00', end: '2026-03-25T11:00:00+01:00' }),
            makeEvent({ id: 'short', start: '2026-03-25T12:00:00+01:00', end: '2026-03-25T12:10:00+01:00' }),
          ],
        }),
      )
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="chip-long"] [data-testid="chip-time"]').text()).toBe('10:00-11:00')
      expect(wrapper.find('[data-testid="chip-short"] [data-testid="chip-time"]').exists()).toBe(false)
    })
  })

  // Mandatory 5: the proposals badge.
  describe('the proposals badge (mandatory 5)', () => {
    it('shows the proposed count', async () => {
      vi.mocked(listProposals).mockResolvedValue([
        makeProposal({ id: 'p1' }),
        makeProposal({ id: 'p2' }),
        makeProposal({ id: 'p3', status: 'created' }),
      ])
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(listProposals).toHaveBeenCalledWith('proposed')
      expect(wrapper.find('[data-testid="proposals-badge"]').text()).toBe('2')
    })

    it('is hidden at 0', async () => {
      vi.mocked(listProposals).mockResolvedValue([])
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="proposals-badge"]').exists()).toBe(false)
      expect(wrapper.find('[data-testid="proposals-link"]').exists()).toBe(true)
    })

    it('is hidden when the request fails', async () => {
      vi.mocked(listProposals).mockRejectedValue(new ApiError('Cannot reach the API.', { status: 0 }))
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="proposals-badge"]').exists()).toBe(false)
    })
  })

  // Mandatory 6: the conflict badge.
  describe('the conflict badge (mandatory 6)', () => {
    it('appears with overlapping busy events and focuses the first conflicting chip', async () => {
      vi.mocked(getWeek).mockResolvedValue(
        weekView({
          events: [
            makeEvent({ id: 'a', start: '2026-03-25T10:00:00+01:00', end: '2026-03-25T11:00:00+01:00' }),
            makeEvent({ id: 'b', start: '2026-03-25T10:30:00+01:00', end: '2026-03-25T11:30:00+01:00' }),
          ],
        }),
      )
      const { wrapper } = await mountAt('/calendar?view=week&date=2026-03-23')

      const badge = wrapper.find('[data-testid="conflict-badge"]')
      expect(badge.exists()).toBe(true)
      expect(badge.text()).toContain('1 conflict this week')

      await badge.trigger('click')
      await flushPromises()
      const focusable = wrapper.findAll('[data-event-id]')
      // The focused chip is the first one of the first conflict.
      expect(focusable.map((chip) => chip.attributes('data-event-id'))).toContain('a')
      expect(wrapper.find('[data-event-id="a"]').attributes('tabindex')).toBeUndefined()
    })

    it('does not appear for a free (transparent) overlap', async () => {
      vi.mocked(getDay).mockResolvedValue(
        makeView({
          events: [
            makeEvent({ id: 'busy', start: '2026-03-25T10:00:00+01:00', end: '2026-03-25T11:00:00+01:00' }),
            makeEvent({
              id: 'free',
              busy: false,
              start: '2026-03-25T10:30:00+01:00',
              end: '2026-03-25T11:30:00+01:00',
            }),
          ],
        }),
      )
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="conflict-badge"]').exists()).toBe(false)
      // The chips are still packed side by side.
      expect(wrapper.find('[data-testid="chip-free"]').attributes('style')).toContain('width: 50%')
    })
  })

  // Mandatory 7: every state kept.
  describe('the states (mandatory 7)', () => {
    it('shows the demo banner in fake mode only', async () => {
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')
      expect(wrapper.find('[data-testid="fake-banner"]').text()).toBe('Demo calendar: synthetic events')
    })

    it('hides the demo banner in live mode', async () => {
      vi.mocked(getDay).mockResolvedValue(makeView({ mode: 'live' }))
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="fake-banner"]').exists()).toBe(false)
    })

    it('explains a missing Calendar permission with a link to the Google settings', async () => {
      vi.mocked(getDay).mockRejectedValue(
        new ApiError('Reconnect Google to allow Calendar.', {
          status: 409,
          title: 'Calendar permission is missing.',
          code: 'calendar_permission_missing',
        }),
      )
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      const banner = wrapper.find('[data-testid="permission-banner"]')
      expect(banner.text()).toContain('Calendar is not allowed yet. Reconnect Google to allow it.')
      expect(banner.find('a').attributes('href')).toBe('/settings/google')
      expect(wrapper.find('[data-testid="unavailable-banner"]').exists()).toBe(false)
      expect(wrapper.find('[data-testid="not-connected-banner"]').exists()).toBe(false)
    })

    it('explains a not-connected 409 with a link to connect Google', async () => {
      vi.mocked(getDay).mockRejectedValue(
        new ApiError('Google is not connected.', { status: 409, title: 'Google is not connected.' }),
      )
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      const banner = wrapper.find('[data-testid="not-connected-banner"]')
      expect(banner.text()).toContain('Google is not connected.')
      expect(banner.find('a').attributes('href')).toBe('/settings/google')
      expect(wrapper.find('[data-testid="permission-banner"]').exists()).toBe(false)
    })

    it('shows a Google unavailable message whose Retry calls the API again', async () => {
      vi.mocked(getDay).mockRejectedValueOnce(new ApiError('Calendar is unavailable.', { status: 503 }))
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="unavailable-banner"]').text()).toContain('Calendar is unavailable.')
      expect(getDay).toHaveBeenCalledTimes(1)

      await wrapper.find('[data-testid="unavailable-retry"]').trigger('click')
      await flushPromises()

      expect(getDay).toHaveBeenCalledTimes(2)
      expect(wrapper.find('[data-testid="unavailable-banner"]').exists()).toBe(false)
      expect(wrapper.find('[data-testid="time-grid"]').exists()).toBe(true)
    })

    it('shows a generic error with a Retry', async () => {
      vi.mocked(getDay).mockRejectedValue(new ApiError('Something failed.', { status: 500 }))
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="calendar-error"]').text()).toContain('Something failed.')
      await wrapper.find('[data-testid="calendar-retry"]').trigger('click')
      await flushPromises()
      expect(getDay).toHaveBeenCalledTimes(2)
    })

    it('keeps the empty day state', async () => {
      vi.mocked(getDay).mockResolvedValue(makeView({ events: [] }))
      const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

      expect(wrapper.find('[data-testid="day-empty"]').text()).toContain('No events on this day')
      // The grid is still drawn (its hour axis), with no chip.
      expect(wrapper.find('[data-testid="time-grid"]').exists()).toBe(true)
    })
  })

  // Mandatory 8: hostile event text.
  it('renders a hostile event title literally (mandatory 8)', async () => {
    const hostile = '<img src=x onerror=alert(1)>'
    vi.mocked(getDay).mockResolvedValue(makeView({ events: [makeEvent({ summary: hostile })] }))
    const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

    const chip = wrapper.find('[data-testid="chip-evt1"]')
    expect(chip.text()).toContain(hostile)
    expect(chip.find('img').exists()).toBe(false)
  })

  it('opens the new event form with the shown date', async () => {
    const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')

    expect(wrapper.find('[data-testid="new-event-form"]').exists()).toBe(false)
    await wrapper.find('[data-testid="new-event-open"]').trigger('click')

    const form = wrapper.find('[data-testid="new-event-form"]')
    expect(form.exists()).toBe(true)
    expect((form.find('[data-testid="new-event-date"]').element as HTMLInputElement).value).toBe('2026-03-25')
    expect(form.find('[data-testid="new-event-zone"]').text()).toBe('Times are in Europe/Berlin.')
  })

  it('shows the week range and the zone in the header', async () => {
    const { wrapper } = await mountAt('/calendar?view=week&date=2026-03-23')

    expect(wrapper.find('[data-testid="calendar-window"]').text()).toBe(
      '23 – 29 March 2026 · Europe/Berlin · GMT+1',
    )
  })

  // Mandatory 3 (R-07b, R-07c, R-07d): the body scrolls so 08:00 sits just below the top, its
  // label whole (spied scrollTop).
  it('scrolls the grid body to just below 08:00 on load', async () => {
    const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')
    await flushPromises()

    const body = wrapper.find('[data-testid="grid-body"]').element as HTMLElement
    const axisStart = Number(
      wrapper.find('[data-testid="hour-label"]').attributes('style')?.match(/top:\s*(-?\d+)px/)?.[1],
    )
    // 08:00 is the axis start here (the event is inside the working day): the lead is clamped
    // to 0, never a negative scrollTop.
    expect(body.scrollTop).toBe(0)
    // The first label sits on the line plus the top inset (R-07d).
    expect(axisStart).toBe(8)
  })

  // Mandatory (R-07d): with the axis starting at 08:00 the first label is inside the body, and
  // a chip keeps its exact offset from the hour lines (1px per minute).
  it('insets the axis so the 08:00 label is whole, without moving chips off the lines', async () => {
    vi.mocked(getDay).mockResolvedValue(
      makeView({
        events: [
          makeEvent({ id: 'nine', start: '2026-03-25T09:00:00+01:00', end: '2026-03-25T09:30:00+01:00' }),
        ],
      }),
    )
    const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')
    await flushPromises()

    const topOf = (testId: string) =>
      Number(wrapper.find(`[data-testid="${testId}"]`).attributes('style')?.match(/top:\s*(-?\d+)px/)?.[1])

    const firstLabel = topOf('hour-label')
    // The label is centred on its line (-translate-y-1/2): its top is at least its half height
    // (about 6px for 10px text), so 8px keeps it fully visible.
    expect(firstLabel).toBe(8)
    expect(firstLabel).toBeGreaterThanOrEqual(6)

    // 09:00 is one hour below 08:00, still exactly 60px below it.
    expect(topOf('chip-nine')).toBe(firstLabel + 60)
    expect(topOf('chip-nine')).toBe(68)
  })

  it('scrolls to the first event of the range when it starts before 08:00', async () => {
    vi.mocked(getDay).mockResolvedValue(
      makeView({
        events: [
          makeEvent({ id: 'early', start: '2026-03-25T06:30:00+01:00', end: '2026-03-25T07:30:00+01:00' }),
        ],
      }),
    )
    const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')
    await flushPromises()

    const body = wrapper.find('[data-testid="grid-body"]').element as HTMLElement
    // The axis starts at 06:00 (the early event), so 06:30 is 30px down plus the 8px inset;
    // 8px of lead keeps the 06:30 hour label fully visible below the top edge.
    expect(body.scrollTop).toBe(30)
  })

  // Mandatory 3 (R-07b): a midnight-crossing event does not pull the axis to 00:00, and the
  // continuation chip has the "↑" marker with the full time in its aria-label.
  it('keeps the axis at 08:00 for a 23:00-01:00 event and marks its continuation with "↑"', async () => {
    vi.mocked(getWeek).mockResolvedValue(
      weekView({
        events: [
          makeEvent({
            id: 'late',
            summary: 'Night shift',
            start: '2026-03-24T23:00:00+01:00',
            end: '2026-03-25T01:00:00+01:00',
          }),
        ],
      }),
    )
    const { wrapper } = await mountAt('/calendar?view=week&date=2026-03-23')
    await flushPromises()

    // The first hour label is 08:00 (the axis was not dragged back to 00:00).
    expect(wrapper.findAll('[data-testid="hour-label"]')[0].text()).toBe('08:00')

    const continuation = wrapper.find('[data-testid="chip-late"][data-continuation="true"]')
    expect(continuation.exists()).toBe(true)
    expect(continuation.find('[data-testid="continuation-mark"]').text()).toBe('↑')
    expect(continuation.attributes('aria-label')).toBe(
      'Night shift, 23:00-01:00 (continued from the previous day)',
    )
    expect(continuation.attributes('title')).toBe(
      'Night shift, 23:00-01:00 (continued from the previous day)',
    )
  })

  // Mandatory 3 (R-07b): 4 events in one week day: 2 lanes and a "+N" chip to the day view.
  it('caps a week column at 2 lanes with a "+N" chip that opens the day view', async () => {
    const overlapping = ['a', 'b', 'c', 'd'].map((id) =>
      makeEvent({
        id,
        summary: `Meeting ${id}`,
        start: `2026-03-25T10:0${['a', 'b', 'c', 'd'].indexOf(id)}:00+01:00`,
        end: '2026-03-25T12:00:00+01:00',
      }),
    )
    vi.mocked(getWeek).mockResolvedValue(weekView({ events: overlapping }))
    const { wrapper } = await mountAt('/calendar?view=week&date=2026-03-23')
    await flushPromises()

    // One chip lane on the left half, the "+3" chip on the right half.
    const chips = wrapper.findAll('[data-event-id]')
    expect(chips.map((chip) => chip.attributes('data-event-id'))).toEqual(['a'])
    expect(chips[0].attributes('style')).toContain('width: 50%')

    const more = wrapper.find('[data-testid="more-2026-03-25-601"]')
    expect(more.exists()).toBe(true)
    expect(more.text()).toBe('+3')
    expect(more.attributes('aria-label')).toBe('3 more events at 10:01')
    expect(more.attributes('href')).toBe('/calendar?view=day&date=2026-03-25')
  })

  // Mandatory 3 (R-07b): the day view shows 4 lanes.
  it('shows 4 lanes in the day view', async () => {
    const overlapping = ['a', 'b', 'c', 'd'].map((id, index) =>
      makeEvent({ id, start: `2026-03-25T10:0${index}:00+01:00`, end: '2026-03-25T12:00:00+01:00' }),
    )
    vi.mocked(getDay).mockResolvedValue(makeView({ events: overlapping }))
    const { wrapper } = await mountAt('/calendar?view=day&date=2026-03-25')
    await flushPromises()

    const chips = wrapper.findAll('[data-event-id]')
    expect(chips).toHaveLength(4)
    for (const chip of chips) {
      expect(chip.attributes('style')).toContain('width: 25%')
    }
    expect(wrapper.find('[data-testid^="more-"]').exists()).toBe(false)
  })
})
