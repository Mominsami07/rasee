import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useCalendarStore } from '../calendar'
import { ApiError } from '../../services/http'
import {
  approveProposal,
  createProposal,
  getDay,
  getEvent,
  getProposal,
  getWeek,
  listProposals,
  rejectProposal,
  updateProposal,
  type CalendarProposalResponse,
  type CalendarViewResponse,
} from '../../services/calendarApi'

vi.mock('../../services/calendarApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../services/calendarApi')>()
  return {
    ...actual,
    getDay: vi.fn(),
    getWeek: vi.fn(),
    getEvent: vi.fn(),
    createProposal: vi.fn(),
    listProposals: vi.fn(),
    getProposal: vi.fn(),
    updateProposal: vi.fn(),
    approveProposal: vi.fn(),
    rejectProposal: vi.fn(),
  }
})

function makeView(overrides: Partial<CalendarViewResponse> = {}): CalendarViewResponse {
  return {
    mode: 'fake',
    timeZone: 'Europe/Berlin',
    from: '2026-03-29T00:00:00+01:00',
    to: '2026-03-30T00:00:00+02:00',
    events: [
      {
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
        conflictIds: ['evt2'],
      },
    ],
    conflicts: [],
    ...overrides,
  }
}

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

describe('useCalendarStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('loads a day and keeps the mode and zone', async () => {
    vi.mocked(getDay).mockResolvedValue(makeView())
    const store = useCalendarStore()

    await store.loadDay('2026-03-29')

    expect(getDay).toHaveBeenCalledWith('2026-03-29')
    expect(store.viewMode).toBe('day')
    expect(store.dayView?.timeZone).toBe('Europe/Berlin')
    expect(store.isFake).toBe(true)
    expect(store.viewError).toBeNull()
  })

  it('loads a week and ignores a stale day answer', async () => {
    let resolveDay: (value: CalendarViewResponse) => void = () => {}
    vi.mocked(getDay).mockImplementation(() => new Promise((resolve) => (resolveDay = resolve)))
    vi.mocked(getWeek).mockResolvedValue(makeView({ to: '2026-04-06T00:00:00+02:00' }))
    const store = useCalendarStore()

    const slowDay = store.loadDay('2026-03-29')
    await store.loadWeek('2026-03-30')
    resolveDay(makeView())
    await slowDay

    expect(store.viewMode).toBe('week')
    expect(store.weekView).not.toBeNull()
    // The late day answer belongs to a superseded request and is dropped.
    expect(store.dayView).toBeNull()
  })

  it('keeps a load error and can retry the same window', async () => {
    vi.mocked(getDay).mockRejectedValueOnce(new ApiError('Calendar is unavailable.', { status: 503 }))
    const store = useCalendarStore()

    await store.loadDay('2026-03-29')
    expect(store.viewError?.status).toBe(503)

    vi.mocked(getDay).mockResolvedValueOnce(makeView())
    await store.reloadView()

    expect(getDay).toHaveBeenLastCalledWith('2026-03-29')
    expect(store.viewError).toBeNull()
    expect(store.dayView).not.toBeNull()
  })

  it('opens one event and keeps a 404 as an error', async () => {
    vi.mocked(getEvent).mockResolvedValueOnce({
      mode: 'fake',
      item: {
        id: 'evt1',
        status: 'confirmed',
        summary: 'Standup',
        description: 'Agenda',
        location: null,
        start: '2026-03-29T10:00:00+02:00',
        end: '2026-03-29T10:30:00+02:00',
        allDay: false,
        busy: true,
        transparency: 'opaque',
        myResponseStatus: null,
        organizerSelf: false,
        htmlLink: null,
      },
    })
    const store = useCalendarStore()

    await store.openEvent('evt1')
    expect(store.selectedEvent?.summary).toBe('Standup')

    vi.mocked(getEvent).mockRejectedValueOnce(new ApiError('Event not found.', { status: 404 }))
    await store.openEvent('gone')
    expect(store.eventError?.status).toBe(404)
    expect(store.selectedEvent).toBeNull()
  })

  it('lists proposals with a status and opens one', async () => {
    vi.mocked(listProposals).mockResolvedValue([makeProposal()])
    vi.mocked(getProposal).mockResolvedValue(makeProposal())
    const store = useCalendarStore()

    await store.loadProposals('proposed')
    await store.openProposal('33333333-3333-3333-3333-333333333333')

    expect(listProposals).toHaveBeenCalledWith('proposed')
    expect(store.proposals).toHaveLength(1)
    expect(store.currentProposal?.summary).toBe('Dentist')
    expect(store.proposalIsProposed).toBe(true)
  })

  it('creates a proposal and keeps all field errors of a 400', async () => {
    vi.mocked(createProposal).mockRejectedValueOnce(
      new ApiError('validation', {
        status: 400,
        errors: {
          summary: ['Summary is required.'],
          start: ['Start is required (RFC3339 with an offset).'],
          end: ['End must be after the start.'],
        },
      }),
    )
    const store = useCalendarStore()

    const result = await store.createNewProposal({ summary: '', start: '', end: '' })

    expect(result).toBeNull()
    expect(Object.keys(store.createFieldErrors).sort()).toEqual(['end', 'start', 'summary'])

    vi.mocked(createProposal).mockResolvedValueOnce(makeProposal())
    const created = await store.createNewProposal({
      summary: 'Dentist',
      start: '2026-03-29T10:00:00+02:00',
      end: '2026-03-29T11:00:00+02:00',
    })
    expect(created?.status).toBe('proposed')
    expect(store.proposals.some((item) => item.id === created?.id)).toBe(true)
  })

  it('saves an edit and replaces the stored proposal', async () => {
    vi.mocked(getProposal).mockResolvedValue(makeProposal())
    vi.mocked(updateProposal).mockResolvedValue(makeProposal({ summary: 'Dentist (moved)' }))
    const store = useCalendarStore()

    await store.openProposal('33333333-3333-3333-3333-333333333333')
    await store.saveProposal({
      summary: 'Dentist (moved)',
      start: '2026-03-29T10:00:00+02:00',
      end: '2026-03-29T11:00:00+02:00',
    })

    expect(updateProposal).toHaveBeenCalledWith('33333333-3333-3333-3333-333333333333', {
      summary: 'Dentist (moved)',
      start: '2026-03-29T10:00:00+02:00',
      end: '2026-03-29T11:00:00+02:00',
    })
    expect(store.currentProposal?.summary).toBe('Dentist (moved)')
    expect(store.proposals[0].summary).toBe('Dentist (moved)')
  })

  it('marks the proposal created only when the server says created', async () => {
    vi.mocked(getProposal).mockResolvedValue(makeProposal())
    vi.mocked(approveProposal).mockResolvedValue({
      id: '33333333-3333-3333-3333-333333333333',
      status: 'created',
      googleEventId: 'abc123',
      htmlLink: 'https://www.google.com/calendar/event?eid=abc123',
      errorCode: null,
      message: 'Event created in your Google Calendar. No invitations were sent.',
    })
    const store = useCalendarStore()

    await store.openProposal('33333333-3333-3333-3333-333333333333')
    await store.approveCurrentProposal()

    expect(store.currentProposal?.status).toBe('created')
    expect(store.proposalDecision?.response?.message).toBe(
      'Event created in your Google Calendar. No invitations were sent.',
    )
  })

  it('never marks a proposal created when the body says failed', async () => {
    vi.mocked(getProposal).mockResolvedValue(makeProposal())
    vi.mocked(approveProposal).mockResolvedValue({
      id: '33333333-3333-3333-3333-333333333333',
      status: 'failed',
      googleEventId: null,
      htmlLink: null,
      errorCode: 'calendar_500',
      message: 'The event was not created in Google Calendar.',
    })
    const store = useCalendarStore()

    await store.openProposal('33333333-3333-3333-3333-333333333333')
    await store.approveCurrentProposal()

    expect(store.currentProposal?.status).toBe('failed')
    expect(store.proposals[0].status).toBe('failed')
    expect(store.proposalDecision?.response?.errorCode).toBe('calendar_500')
  })

  it('reloads on a 409 and keeps the error, never created', async () => {
    vi.mocked(getProposal)
      .mockResolvedValueOnce(makeProposal())
      .mockResolvedValueOnce(makeProposal({ status: 'created', googleEventId: 'abc123' }))
    vi.mocked(approveProposal).mockRejectedValue(
      new ApiError('Proposal is not proposed.', { status: 409 }),
    )
    const store = useCalendarStore()

    await store.openProposal('33333333-3333-3333-3333-333333333333')
    await store.approveCurrentProposal()

    // The stored state is reloaded (the server knows it), the error is shown next to it.
    expect(getProposal).toHaveBeenCalledTimes(2)
    expect(store.currentProposal?.status).toBe('created')
    expect(store.proposalDecision?.error?.status).toBe(409)
    expect(store.proposalDecision?.response).toBeNull()
  })

  it('keeps a 5xx as an error and leaves the proposal proposed', async () => {
    vi.mocked(getProposal).mockResolvedValue(makeProposal())
    vi.mocked(approveProposal).mockRejectedValue(
      new ApiError('The server failed to handle the request.', { status: 500 }),
    )
    const store = useCalendarStore()

    await store.openProposal('33333333-3333-3333-3333-333333333333')
    await store.approveCurrentProposal()

    expect(store.currentProposal?.status).toBe('proposed')
    expect(store.proposals[0].status).toBe('proposed')
    expect(store.proposalDecision?.error?.status).toBe(500)
    expect(store.proposalDecision?.response).toBeNull()
  })

  it('rejects a proposal and applies the served status', async () => {
    vi.mocked(getProposal).mockResolvedValue(makeProposal())
    vi.mocked(rejectProposal).mockResolvedValue({
      id: '33333333-3333-3333-3333-333333333333',
      status: 'rejected',
      googleEventId: null,
      htmlLink: null,
      errorCode: null,
      message: 'The event was rejected. Nothing was created in Google Calendar.',
    })
    const store = useCalendarStore()

    await store.openProposal('33333333-3333-3333-3333-333333333333')
    await store.rejectCurrentProposal()

    expect(store.currentProposal?.status).toBe('rejected')
    expect(store.proposalIsProposed).toBe(false)
    expect(store.proposalDecision?.response?.status).toBe('rejected')
  })
})
