import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import CalendarProposalsView from '../CalendarProposalsView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import { listProposals, type CalendarProposalResponse } from '../../../services/calendarApi'

vi.mock('../../../services/calendarApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/calendarApi')>()
  return { ...actual, listProposals: vi.fn() }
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

async function mountView() {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/calendar/proposals')
  await router.isReady()

  const wrapper = mount(CalendarProposalsView, { global: { plugins: [router, createPinia()] } })
  await flushPromises()
  return wrapper
}

describe('CalendarProposalsView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(listProposals).mockResolvedValue([makeProposal()])
  })

  it('lists the proposals with their status, summary and time', async () => {
    const wrapper = await mountView()

    expect(listProposals).toHaveBeenCalledWith(null)
    const item = wrapper.find('[data-testid="proposal-item-33333333-3333-3333-3333-333333333333"]')
    expect(item.find('[data-testid="proposal-item-summary"]').text()).toBe('Dentist')
    expect(item.find('[data-testid="proposal-item-status"]').text()).toBe('proposed')
    expect(item.find('[data-testid="proposal-item-time"]').text()).toContain('Europe/Berlin')
  })

  it('filters by status through the filter pills', async () => {
    const wrapper = await mountView()

    await wrapper.find('[data-testid="proposal-filter-created"]').trigger('click')
    await flushPromises()

    expect(listProposals).toHaveBeenLastCalledWith('created')
    expect(wrapper.find('[data-testid="proposal-filter-created"]').attributes('aria-pressed')).toBe('true')
  })

  it('shows the empty state when the list is empty', async () => {
    vi.mocked(listProposals).mockResolvedValue([])
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="proposals-empty"]').exists()).toBe(true)
  })

  it('shows the error state', async () => {
    vi.mocked(listProposals).mockRejectedValue(new ApiError('API down', { status: 500 }))
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="proposals-error"]').text()).toContain('API down')
  })

  // Mandatory 2: one test per proposal status, each mapping to its tone.
  it.each([
    ['proposed', 'warning'],
    ['approving', 'info'],
    ['created', 'success'],
    ['rejected', 'muted'],
    ['failed', 'danger'],
  ] as const)('shows the %s item status with the %s tone', async (status, tone) => {
    vi.mocked(listProposals).mockResolvedValue([makeProposal({ status })])
    const wrapper = await mountView()

    const pill = wrapper.find('[data-testid="proposal-item-status"]')
    expect(pill.attributes('data-tone')).toBe(tone)
    expect(pill.text()).toBe(status)
  })

  // Mandatory 3: a hostile proposal summary renders literally.
  it('renders a hostile proposal summary literally', async () => {
    const hostile = '<img src=x onerror=alert(1)> <script>alert(2)</script>'
    vi.mocked(listProposals).mockResolvedValue([makeProposal({ summary: hostile })])
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="proposal-item-summary"]').text()).toBe(hostile)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  // Mandatory 1: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const wrapper = await mountView()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="proposals-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="proposals-list"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
