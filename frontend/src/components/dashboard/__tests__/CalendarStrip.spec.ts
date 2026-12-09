import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import CalendarStrip from '../CalendarStrip.vue'
import { createAppRouter } from '../../../router'
import type { DashboardBriefingResponse } from '../../../services/dashboardApi'

function makeBriefing(overrides: Partial<DashboardBriefingResponse> = {}): DashboardBriefingResponse {
  return {
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    generatedAt: '2026-12-08T09:00:00+01:00',
    tasks: {
      sections: { overdue: [], dueToday: [], highPriority: [], inProgress: [] },
      counts: { overdue: 0, dueToday: 0, open: 0 },
    },
    calendar: {
      state: 'ok',
      events: [
        {
          id: 'evt1',
          summary: 'Late deployment',
          location: null,
          start: '2026-12-08T23:00:00+01:00',
          end: '2026-12-09T01:00:00+01:00',
          allDay: false,
          busy: true,
          status: 'confirmed',
          myResponseStatus: 'accepted',
          htmlLink: null,
          conflictIds: [],
        },
      ],
      busy: [{ start: '2026-12-08T23:00:00+01:00', end: '2026-12-09T01:00:00+01:00' }],
      allDayEventCount: 0,
      freeSlots: [{ start: '2026-12-08T09:00:00+01:00', end: '2026-12-08T17:00:00+01:00' }],
    },
    ...overrides,
  }
}

async function mountStrip(briefing: DashboardBriefingResponse | null) {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/dashboard')
  await router.isReady()
  return mount(CalendarStrip, { props: { briefing }, global: { plugins: [router] } })
}

describe('CalendarStrip', () => {
  // Mandatory 8: the segments.
  it('draws a busy and a free segment with their labels', async () => {
    const wrapper = await mountStrip(makeBriefing())

    expect(wrapper.find('[data-testid="strip-bar"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="strip-segment-free-0"]').attributes('data-kind')).toBe('free')
    expect(wrapper.find('[data-testid="strip-segment-busy-1"]').attributes('data-kind')).toBe('busy')
    expect(wrapper.find('[data-testid="strip-label-0"]').text()).toBe('Free 09:00–17:00')
    expect(wrapper.find('[data-testid="strip-label-1"]').text()).toBe('Busy 23:00–01:00')
  })

  it('lists the events with their time', async () => {
    const wrapper = await mountStrip(makeBriefing())

    const events = wrapper.find('[data-testid="calendar-events"]')
    expect(events.text()).toContain('23:00-01:00')
    expect(events.text()).toContain('Late deployment')
  })

  // Mandatory 8: the not-connected note, with the link to the settings.
  it('shows the not-connected note with the Google settings link', async () => {
    const wrapper = await mountStrip(
      makeBriefing({
        calendar: { state: 'notConnected', events: [], busy: [], allDayEventCount: 0, freeSlots: [] },
      }),
    )

    const note = wrapper.find('[data-testid="calendar-not-connected"]')
    expect(note.text()).toContain('Google is not connected.')
    expect(note.find('a').attributes('href')).toBe('/settings/google')
    expect(wrapper.find('[data-testid="strip-bar"]').exists()).toBe(false)
  })

  it.each([
    ['permissionMissing', 'calendar-permission-missing', 'Calendar is not allowed yet.'],
    ['unavailable', 'calendar-unavailable', 'Calendar could not be read right now.'],
  ] as const)('keeps the %s note', async (state, testId, text) => {
    const wrapper = await mountStrip(
      makeBriefing({
        calendar: { state, events: [], busy: [], allDayEventCount: 0, freeSlots: [] },
      }),
    )

    expect(wrapper.find(`[data-testid="${testId}"]`).text()).toContain(text)
  })

  it('shows the empty event line when the day has no event', async () => {
    const wrapper = await mountStrip(
      makeBriefing({
        calendar: { state: 'ok', events: [], busy: [], allDayEventCount: 0, freeSlots: [] },
      }),
    )

    expect(wrapper.find('[data-testid="calendar-events-empty"]').text()).toBe('No events on this day.')
    expect(wrapper.find('[data-testid="strip-empty"]').text()).toBe('No free or busy time recorded.')
  })
})
