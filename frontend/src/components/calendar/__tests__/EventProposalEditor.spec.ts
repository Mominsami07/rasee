import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import EventProposalEditor from '../EventProposalEditor.vue'
import { useCalendarStore } from '../../../stores/calendar'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  approveProposal,
  getProposal,
  rejectProposal,
  updateProposal,
  type CalendarProposalResponse,
} from '../../../services/calendarApi'

vi.mock('../../../services/calendarApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/calendarApi')>()
  return {
    ...actual,
    getProposal: vi.fn(),
    updateProposal: vi.fn(),
    approveProposal: vi.fn(),
    rejectProposal: vi.fn(),
  }
})

const CONFIRM_TEXT = 'This creates the event in your Google Calendar. No invitations are sent.'

function makeProposal(overrides: Partial<CalendarProposalResponse> = {}): CalendarProposalResponse {
  return {
    id: '33333333-3333-3333-3333-333333333333',
    summary: 'Dentist',
    description: null,
    location: 'Main street 1',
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

/** Mounts the editor with the store's current proposal already loaded. */
async function mountEditor(proposal: CalendarProposalResponse) {
  vi.mocked(getProposal).mockResolvedValue(proposal)

  const router = createAppRouter(createMemoryHistory())
  await router.push('/calendar/proposals')
  await router.isReady()
  const pinia = createPinia()

  const store = useCalendarStore(pinia)
  await store.openProposal(proposal.id)

  const wrapper = mount(EventProposalEditor, { global: { plugins: [router, pinia] } })
  await flushPromises()
  return { wrapper, store }
}

describe('EventProposalEditor', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('shows the fields of the proposal in its zone', async () => {
    const { wrapper } = await mountEditor(makeProposal())

    expect((wrapper.find('[data-testid="proposal-summary"]').element as HTMLInputElement).value).toBe('Dentist')
    expect((wrapper.find('[data-testid="proposal-date"]').element as HTMLInputElement).value).toBe('2026-03-29')
    expect((wrapper.find('[data-testid="proposal-start"]').element as HTMLInputElement).value).toBe('10:00')
    expect((wrapper.find('[data-testid="proposal-end"]').element as HTMLInputElement).value).toBe('11:00')
  })

  it('lists the overlapping busy events', async () => {
    const { wrapper } = await mountEditor(
      makeProposal({ conflictsWith: [{ id: 'evt1', summary: 'Standup' }, { id: 'evt2', summary: null }] }),
    )

    expect(wrapper.find('[data-testid="proposal-conflicts"]').text()).toBe('Overlaps: Standup, evt2')
  })

  it('says the conflict check was unavailable', async () => {
    const { wrapper } = await mountEditor(
      makeProposal({ conflictCheck: 'unavailable', conflictsWith: [] }),
    )

    expect(wrapper.find('[data-testid="conflict-unavailable"]').text()).toBe('Conflict check unavailable')
  })

  it('opens the confirm step with the exact sentence and the stored summary and time', async () => {
    const { wrapper } = await mountEditor(makeProposal())

    expect(wrapper.find('[data-testid="approve-confirmation"]').exists()).toBe(false)
    await wrapper.find('[data-testid="proposal-approve-open"]').trigger('click')

    const confirm = wrapper.find('[data-testid="approve-confirmation"]')
    expect(confirm.exists()).toBe(true)
    expect(confirm.find('[data-testid="approve-confirmation-text"]').text()).toBe(CONFIRM_TEXT)
    expect(confirm.find('[data-testid="approve-confirmation-summary"]').text()).toBe('Dentist')
    expect(confirm.find('[data-testid="approve-confirmation-time"]').text()).toContain('10:00-11:00')
  })

  it('approves only after the confirm click', async () => {
    vi.mocked(approveProposal).mockResolvedValue({
      id: '33333333-3333-3333-3333-333333333333',
      status: 'created',
      googleEventId: 'abc123',
      htmlLink: 'https://www.google.com/calendar/event?eid=abc123',
      errorCode: null,
      message: 'Event created in your Google Calendar. No invitations were sent.',
    })
    const { wrapper } = await mountEditor(makeProposal())

    await wrapper.find('[data-testid="proposal-approve-open"]').trigger('click')
    await flushPromises()
    expect(approveProposal).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="approve-confirm"]').trigger('click')
    await flushPromises()

    expect(approveProposal).toHaveBeenCalledTimes(1)
    expect(approveProposal).toHaveBeenCalledWith('33333333-3333-3333-3333-333333333333')
  })

  it('is disabled while there are unsaved edits, and an edit closes the confirm step', async () => {
    const { wrapper } = await mountEditor(makeProposal())

    await wrapper.find('[data-testid="proposal-approve-open"]').trigger('click')
    expect(wrapper.find('[data-testid="approve-confirmation"]').exists()).toBe(true)

    await wrapper.find('[data-testid="proposal-summary"]').setValue('Dentist (changed)')

    expect(wrapper.find('[data-testid="approve-confirmation"]').exists()).toBe(false)
    const approve = wrapper.find('[data-testid="proposal-approve-open"]')
    expect(approve.attributes('disabled')).toBeDefined()
    expect(wrapper.find('[data-testid="proposal-dirty-note"]').text()).toBe('Save your changes first.')
  })

  it('enables the approval again after the edit is saved', async () => {
    vi.mocked(updateProposal).mockResolvedValue(makeProposal({ summary: 'Dentist (changed)' }))
    const { wrapper } = await mountEditor(makeProposal())

    await wrapper.find('[data-testid="proposal-summary"]').setValue('Dentist (changed)')
    await wrapper.find('[data-testid="proposal-editor"] form').trigger('submit')
    await flushPromises()

    expect(updateProposal).toHaveBeenCalledWith(
      '33333333-3333-3333-3333-333333333333',
      expect.objectContaining({ summary: 'Dentist (changed)' }),
    )
    expect(wrapper.find('[data-testid="proposal-approve-open"]').attributes('disabled')).toBeUndefined()
  })

  it('shows the server message and the Google link after a created decision', async () => {
    const message = 'Event created in your Google Calendar. No invitations were sent.'
    vi.mocked(approveProposal).mockResolvedValue({
      id: '33333333-3333-3333-3333-333333333333',
      status: 'created',
      googleEventId: 'abc123',
      htmlLink: 'https://www.google.com/calendar/event?eid=abc123',
      errorCode: null,
      message,
    })
    const { wrapper } = await mountEditor(makeProposal())

    await wrapper.find('[data-testid="proposal-approve-open"]').trigger('click')
    await wrapper.find('[data-testid="approve-confirm"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="proposal-decision-message"]').text()).toBe(message)
    const link = wrapper.find('[data-testid="proposal-google-link"]')
    expect(link.text()).toBe('Open in Google Calendar')
    expect(link.attributes('rel')).toBe('noopener noreferrer')
    expect(wrapper.find('[data-testid="proposal-not-created"]').exists()).toBe(false)
  })

  it('shows a failed decision honestly: the error code and "Not created"', async () => {
    vi.mocked(approveProposal).mockResolvedValue({
      id: '33333333-3333-3333-3333-333333333333',
      status: 'failed',
      googleEventId: null,
      htmlLink: null,
      errorCode: 'calendar_500',
      message: 'The event was not created in Google Calendar.',
    })
    const { wrapper } = await mountEditor(makeProposal())

    await wrapper.find('[data-testid="proposal-approve-open"]').trigger('click')
    await wrapper.find('[data-testid="approve-confirm"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="proposal-not-created"]').text()).toBe('Not created (calendar_500)')
    expect(wrapper.find('[data-testid="proposal-google-link"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="proposal-decision-message"]').text()).toBe(
      'The event was not created in Google Calendar.',
    )
  })

  it('never shows a Google link for a hostile htmlLink', async () => {
    vi.mocked(approveProposal).mockResolvedValue({
      id: '33333333-3333-3333-3333-333333333333',
      status: 'created',
      googleEventId: 'abc123',
      htmlLink: 'javascript:alert(1)',
      errorCode: null,
      message: 'Event created in your Google Calendar. No invitations were sent.',
    })
    const { wrapper } = await mountEditor(makeProposal())

    await wrapper.find('[data-testid="proposal-approve-open"]').trigger('click')
    await wrapper.find('[data-testid="approve-confirm"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="proposal-google-link"]').exists()).toBe(false)
    expect(wrapper.findAll('a').map((link) => link.attributes('href'))).not.toContain('javascript:alert(1)')
  })

  it('is read-only when the proposal is not proposed any more', async () => {
    const { wrapper } = await mountEditor(makeProposal({ status: 'created', googleEventId: 'abc123' }))

    expect(wrapper.find('[data-testid="proposal-status"]').text()).toContain('(read-only)')
    expect(wrapper.find('[data-testid="proposal-save"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="proposal-reject"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="proposal-approve-open"]').exists()).toBe(false)
    expect((wrapper.find('[data-testid="proposal-summary"]').element as HTMLInputElement).readOnly).toBe(true)
  })

  it('rejects a proposal without any approve', async () => {
    vi.mocked(rejectProposal).mockResolvedValue({
      id: '33333333-3333-3333-3333-333333333333',
      status: 'rejected',
      googleEventId: null,
      htmlLink: null,
      errorCode: null,
      message: 'The event was rejected. Nothing was created in Google Calendar.',
    })
    const { wrapper } = await mountEditor(makeProposal())

    await wrapper.find('[data-testid="proposal-reject"]').trigger('click')
    await flushPromises()

    expect(rejectProposal).toHaveBeenCalledTimes(1)
    expect(approveProposal).not.toHaveBeenCalled()
    expect(wrapper.find('[data-testid="proposal-status"]').text()).toContain('rejected')
  })

  it('has no delete, invite or edit-in-Google action', async () => {
    const { wrapper } = await mountEditor(makeProposal())

    const texts = wrapper.findAll('button').map((button) => button.text().toLowerCase())
    expect(texts.some((text) => text.includes('delete'))).toBe(false)
    expect(texts.some((text) => text.includes('invite'))).toBe(false)
    expect(texts.some((text) => text.includes('send'))).toBe(false)
  })

  // Mandatory 2: one test per proposal status, each mapping to its tone.
  it.each([
    ['proposed', 'warning'],
    ['approving', 'info'],
    ['created', 'success'],
    ['rejected', 'muted'],
    ['failed', 'danger'],
  ] as const)('shows the %s status with the %s tone', async (status, tone) => {
    const { wrapper } = await mountEditor(makeProposal({ status }))

    expect(wrapper.find('[data-testid="proposal-status-pill"]').attributes('data-tone')).toBe(tone)
    expect(wrapper.find('[data-testid="proposal-status-pill"]').text()).toBe(status)
  })

  it('shows every field error of one 400 at once', async () => {
    vi.mocked(updateProposal).mockRejectedValue(
      new ApiError('rejected', {
        status: 400,
        errors: {
          summary: ['Summary is required.'],
          start: ['Start is required.'],
          end: ['End must be after the start.'],
          location: ['Location must not contain a line break.'],
          description: ['Description is too long.'],
        },
      }),
    )
    const { wrapper } = await mountEditor(makeProposal())

    await wrapper.find('[data-testid="proposal-summary"]').setValue('Dentist (changed)')
    await wrapper.find('[data-testid="proposal-editor"] form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="proposal-error-summary"]').text()).toBe('Summary is required.')
    expect(wrapper.find('[data-testid="proposal-error-start"]').text()).toBe('Start is required.')
    expect(wrapper.find('[data-testid="proposal-error-end"]').text()).toBe('End must be after the start.')
    expect(wrapper.find('[data-testid="proposal-error-location"]').text()).toBe(
      'Location must not contain a line break.',
    )
    expect(wrapper.find('[data-testid="proposal-error-description"]').text()).toBe(
      'Description is too long.',
    )
  })

  // Mandatory 1: the editor renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const { wrapper } = await mountEditor(makeProposal())

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="proposal-editor"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="proposal-summary"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
