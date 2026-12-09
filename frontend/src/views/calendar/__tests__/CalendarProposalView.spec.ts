import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import CalendarProposalView from '../CalendarProposalView.vue'
import { createAppRouter } from '../../../router'
import { getProposal, type CalendarProposalResponse } from '../../../services/calendarApi'

vi.mock('../../../services/calendarApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/calendarApi')>()
  return { ...actual, getProposal: vi.fn() }
})

function makeProposal(overrides: Partial<CalendarProposalResponse> = {}): CalendarProposalResponse {
  return {
    id: '33333333-3333-3333-3333-333333333333',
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

async function mountAt(id = 'p1') {
  const router = createAppRouter(createMemoryHistory())
  await router.push(`/calendar/proposals/${id}`)
  await router.isReady()

  const wrapper = mount(CalendarProposalView, { global: { plugins: [router, createPinia()] } })
  await flushPromises()
  return wrapper
}

describe('CalendarProposalView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(getProposal).mockResolvedValue(makeProposal())
  })

  it('loads the proposal of the route and shows the editor', async () => {
    const wrapper = await mountAt('p1')

    expect(getProposal).toHaveBeenCalledWith('p1')
    expect(wrapper.find('[data-testid="proposal-page"] h1').text()).toBe('Event proposal')
    expect(wrapper.find('[data-testid="proposal-editor"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="back-to-proposals"]').attributes('href')).toBe(
      '/calendar/proposals',
    )
  })

  // Mandatory 1: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const wrapper = await mountAt()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="proposal-page"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="proposal-editor"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
