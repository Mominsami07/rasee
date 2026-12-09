import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import CalendarEventView from '../CalendarEventView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import { getEvent, type CalendarEventDetail, type CalendarEventResponse } from '../../../services/calendarApi'

vi.mock('../../../services/calendarApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/calendarApi')>()
  return { ...actual, getEvent: vi.fn() }
})

function makeDetail(overrides: Partial<CalendarEventDetail> = {}): CalendarEventDetail {
  return {
    id: 'evt1',
    status: 'confirmed',
    summary: 'Standup',
    description: 'Agenda:\n- numbers\n- plans',
    location: 'Room 1',
    start: '2026-03-29T10:00:00+02:00',
    end: '2026-03-29T10:30:00+02:00',
    allDay: false,
    busy: true,
    transparency: 'opaque',
    myResponseStatus: 'accepted',
    organizerSelf: false,
    htmlLink: null,
    ...overrides,
  }
}

function makeResponse(overrides: Partial<CalendarEventDetail> = {}): CalendarEventResponse {
  return { mode: 'fake', item: makeDetail(overrides) }
}

async function mountAt(path = '/calendar/events/evt1') {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(CalendarEventView, { global: { plugins: [router, createPinia()] } })
  await flushPromises()
  return { wrapper, router }
}

describe('CalendarEventView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(getEvent).mockResolvedValue(makeResponse())
  })

  it('loads the event of the route (deep link) and shows it as text', async () => {
    const { wrapper } = await mountAt()

    expect(getEvent).toHaveBeenCalledWith('evt1')
    expect(wrapper.find('[data-testid="event-summary"]').text()).toBe('Standup')
    expect(wrapper.find('[data-testid="event-time"]').text()).toContain('Sunday, 29 March 2026, 10:00-10:30')
    expect(wrapper.find('[data-testid="event-location"]').text()).toBe('Room 1')
    const description = wrapper.find('[data-testid="event-description"]')
    expect(description.text()).toContain('Agenda:')
    expect(description.classes()).toContain('whitespace-pre-wrap')
  })

  it('shows the organizer note only for an event I organized', async () => {
    vi.mocked(getEvent).mockResolvedValue(makeResponse({ organizerSelf: true }))
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="event-organizer"]').text()).toBe('You organized this event.')
  })

  it('shows no organizer note otherwise', async () => {
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="event-organizer"]').exists()).toBe(false)
  })

  it('offers "Open in Google Calendar" for a Google Calendar link', async () => {
    vi.mocked(getEvent).mockResolvedValue(
      makeResponse({ htmlLink: 'https://www.google.com/calendar/event?eid=abc' }),
    )
    const { wrapper } = await mountAt()

    const link = wrapper.find('[data-testid="event-google-link"]')
    expect(link.text()).toBe('Open in Google Calendar')
    expect(link.attributes('href')).toBe('https://www.google.com/calendar/event?eid=abc')
    expect(link.attributes('target')).toBe('_blank')
    expect(link.attributes('rel')).toBe('noopener noreferrer')
  })

  it.each([
    ['javascript:alert(1)'],
    ['https://evil.example/'],
    ['http://www.google.com/calendar/event?eid=abc'],
  ])('renders no link for htmlLink %s', async (htmlLink) => {
    vi.mocked(getEvent).mockResolvedValue(makeResponse({ htmlLink }))
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="event-google-link"]').exists()).toBe(false)
    expect(wrapper.findAll('a').map((link) => link.attributes('href'))).not.toContain(htmlLink)
  })

  it('shows a load error with a retry', async () => {
    vi.mocked(getEvent).mockRejectedValueOnce(new ApiError('Event not found.', { status: 404 }))
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="event-error"]').text()).toContain('Event not found.')

    await wrapper.find('[data-testid="event-retry"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('[data-testid="event-detail"]').exists()).toBe(true)
  })

  it('renders a hostile summary, description and location literally: no img, no script', async () => {
    const hostile = '<img src=x onerror=alert(1)> <script>alert(2)</script>'
    vi.mocked(getEvent).mockResolvedValue(
      makeResponse({ summary: hostile, description: hostile, location: hostile }),
    )
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="event-summary"]').text()).toBe(hostile)
    expect(wrapper.find('[data-testid="event-description"]').text()).toBe(hostile)
    expect(wrapper.find('[data-testid="event-location"]').text()).toBe(hostile)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  // Mandatory 1: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const { wrapper } = await mountAt()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="event-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="event-detail"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
