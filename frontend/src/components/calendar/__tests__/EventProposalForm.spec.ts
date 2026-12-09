import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import EventProposalForm from '../EventProposalForm.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import { createProposal, type CalendarProposalResponse } from '../../../services/calendarApi'

vi.mock('../../../services/calendarApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/calendarApi')>()
  return { ...actual, createProposal: vi.fn() }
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

async function mountForm(timeZone = 'Europe/Berlin', defaultDate: string | null = '2026-06-15') {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/calendar')
  await router.isReady()

  const wrapper = mount(EventProposalForm, {
    props: { timeZone, defaultDate },
    global: { plugins: [router, createPinia()] },
  })
  await flushPromises()
  return { wrapper, router }
}

describe('EventProposalForm', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('builds the RFC3339 values with the zone offset of a normal date', async () => {
    vi.mocked(createProposal).mockResolvedValue(makeProposal())
    const { wrapper } = await mountForm('Europe/Berlin', '2026-06-15')

    await wrapper.find('[data-testid="new-event-summary"]').setValue('Dentist')
    await wrapper.find('[data-testid="new-event-start"]').setValue('10:00')
    await wrapper.find('[data-testid="new-event-end"]').setValue('11:00')
    await wrapper.find('[data-testid="new-event-location"]').setValue('Main street 1')
    await wrapper.find('[data-testid="new-event-form"] form').trigger('submit')
    await flushPromises()

    expect(createProposal).toHaveBeenCalledWith({
      summary: 'Dentist',
      description: null,
      location: 'Main street 1',
      start: '2026-06-15T10:00:00+02:00',
      end: '2026-06-15T11:00:00+02:00',
    })
  })

  it('uses the DST offset of the date (Europe/Berlin, 2026-03-29)', async () => {
    vi.mocked(createProposal).mockResolvedValue(makeProposal())
    const { wrapper } = await mountForm('Europe/Berlin', '2026-03-29')

    await wrapper.find('[data-testid="new-event-summary"]').setValue('Dentist')
    await wrapper.find('[data-testid="new-event-start"]').setValue('01:00')
    await wrapper.find('[data-testid="new-event-end"]').setValue('10:00')
    await wrapper.find('[data-testid="new-event-form"] form').trigger('submit')
    await flushPromises()

    expect(createProposal).toHaveBeenCalledWith(
      expect.objectContaining({
        start: '2026-03-29T01:00:00+01:00',
        end: '2026-03-29T10:00:00+02:00',
      }),
    )
  })

  it('refuses a time skipped by the clock change without calling the API', async () => {
    const { wrapper } = await mountForm('Europe/Berlin', '2026-03-29')

    await wrapper.find('[data-testid="new-event-summary"]').setValue('Dentist')
    await wrapper.find('[data-testid="new-event-start"]').setValue('02:30')
    await wrapper.find('[data-testid="new-event-end"]').setValue('03:30')
    await wrapper.find('[data-testid="new-event-form"] form').trigger('submit')
    await flushPromises()

    expect(createProposal).not.toHaveBeenCalled()
    expect(wrapper.find('[data-testid="new-event-time-error"]').text()).toContain('does not exist')
  })

  it('shows every field error of a 400 at once', async () => {
    vi.mocked(createProposal).mockRejectedValue(
      new ApiError('validation', {
        status: 400,
        errors: {
          summary: ['Summary is required.'],
          start: ['Start is required (RFC3339 with an offset).'],
          end: ['End must be after the start.'],
          location: ['Location must not contain a line break.'],
        },
      }),
    )
    const { wrapper } = await mountForm()

    await wrapper.find('[data-testid="new-event-form"] form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="new-event-error-summary"]').text()).toBe('Summary is required.')
    expect(wrapper.find('[data-testid="new-event-error-start"]').text()).toContain('Start is required')
    expect(wrapper.find('[data-testid="new-event-error-end"]').text()).toBe('End must be after the start.')
    expect(wrapper.find('[data-testid="new-event-error-location"]').text()).toContain('line break')
    expect(wrapper.find('[data-testid="new-event-created"]').exists()).toBe(false)
  })

  it('shows a stored proposal and tells that nothing was sent to Google', async () => {
    vi.mocked(createProposal).mockResolvedValue(makeProposal())
    const { wrapper } = await mountForm()

    await wrapper.find('[data-testid="new-event-summary"]').setValue('Dentist')
    await wrapper.find('[data-testid="new-event-form"] form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="new-event-created"]').text()).toContain(
      'Nothing was sent to Google Calendar',
    )
    expect(wrapper.emitted('created')?.[0]).toEqual(['33333333-3333-3333-3333-333333333333'])
  })

  it('keeps a non-field failure as one message', async () => {
    vi.mocked(createProposal).mockRejectedValue(new ApiError('Cannot reach the API.', { status: 0 }))
    const { wrapper } = await mountForm()

    await wrapper.find('[data-testid="new-event-form"] form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="new-event-error"]').text()).toBe('Cannot reach the API.')
  })

  // Mandatory 1: the form renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const { wrapper } = await mountForm()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="new-event-form"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="new-event-summary"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
