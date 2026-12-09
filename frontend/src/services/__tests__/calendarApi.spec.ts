import { describe, expect, it, vi } from 'vitest'
import { ApiError } from '../http'
import {
  approveProposal,
  createProposal,
  getDay,
  getEvent,
  getProposal,
  getWeek,
  isCalendarPermissionMissing,
  listProposals,
  rejectProposal,
  updateProposal,
  type CalendarProposalResponse,
  type CalendarViewResponse,
} from '../calendarApi'

function jsonResponse(status: number, body: unknown): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as unknown as Response
}

const day: CalendarViewResponse = {
  mode: 'fake',
  timeZone: 'Europe/Berlin',
  from: '2026-03-29T00:00:00+01:00',
  to: '2026-03-30T00:00:00+02:00',
  events: [
    {
      id: 'evt1',
      summary: 'Standup',
      location: 'Room 1',
      start: '2026-03-29T10:00:00+02:00',
      end: '2026-03-29T10:30:00+02:00',
      allDay: false,
      busy: true,
      status: 'confirmed',
      myResponseStatus: 'accepted',
      htmlLink: 'https://www.google.com/calendar/event?eid=1',
      conflictIds: ['evt2'],
    },
  ],
  conflicts: [{ eventIds: ['evt1', 'evt2'], start: '2026-03-29T10:00:00+02:00', end: '2026-03-29T10:30:00+02:00' }],
}

const proposal: CalendarProposalResponse = {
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
  conflictsWith: [{ id: 'evt1', summary: 'Standup' }],
  conflictCheck: 'checked',
}

describe('calendarApi reads', () => {
  it('reads a day with and without a date', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, day))

    const result = await getDay('2026-03-29', { fetchImpl: fetchMock })
    await getDay(null, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/calendar/day?date=2026-03-29')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('GET')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/calendar/day')
    expect(result.timeZone).toBe('Europe/Berlin')
    expect(result.events[0].conflictIds).toEqual(['evt2'])
  })

  it('reads a week from its Monday', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, { ...day, to: '2026-04-06T00:00:00+02:00' }))

    await getWeek('2026-03-30', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/calendar/week?start=2026-03-30')
  })

  it('reads one event by its encoded id', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(200, {
        mode: 'fake',
        item: {
          id: 'evt/1',
          status: 'confirmed',
          summary: 'Standup',
          description: 'Line one\nLine two',
          location: null,
          start: '2026-03-29T10:00:00+02:00',
          end: '2026-03-29T10:30:00+02:00',
          allDay: false,
          busy: true,
          transparency: 'opaque',
          myResponseStatus: null,
          organizerSelf: true,
          htmlLink: null,
        },
      }),
    )

    const result = await getEvent('evt/1', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/calendar/events/evt%2F1')
    expect(result.item.description).toContain('Line two')
  })

  it('keeps a 404 of an event as an ApiError', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(404, { title: 'Event not found.', status: 404 }))

    const error = (await getEvent('gone', { fetchImpl: fetchMock }).catch((caught: ApiError) => caught)) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.isNotFound).toBe(true)
  })
})

describe('calendarApi proposals', () => {
  it('creates a proposal with a POST body (nothing is sent to Google)', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, proposal))

    const created = await createProposal(
      {
        summary: 'Dentist',
        description: 'Checkup',
        location: 'Main street 1',
        start: '2026-03-29T10:00:00+02:00',
        end: '2026-03-29T11:00:00+02:00',
      },
      { fetchImpl: fetchMock },
    )

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/calendar/proposals')
    expect(init.method).toBe('POST')
    expect(JSON.parse(String(init.body))).toEqual({
      summary: 'Dentist',
      description: 'Checkup',
      location: 'Main street 1',
      start: '2026-03-29T10:00:00+02:00',
      end: '2026-03-29T11:00:00+02:00',
    })
    expect(created.status).toBe('proposed')
  })

  it('sends null for an empty description and location', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, proposal))

    await createProposal(
      { summary: 'Dentist', start: '2026-03-29T10:00:00+02:00', end: '2026-03-29T11:00:00+02:00' },
      { fetchImpl: fetchMock },
    )

    expect(JSON.parse(String(fetchMock.mock.calls[0][1]?.body))).toEqual({
      summary: 'Dentist',
      description: null,
      location: null,
      start: '2026-03-29T10:00:00+02:00',
      end: '2026-03-29T11:00:00+02:00',
    })
  })

  it('reports every field error of a 400 at once', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: {
          summary: ['Summary is required.'],
          start: ['Start is required (RFC3339 with an offset).'],
          end: ['End must be after the start.'],
        },
      }),
    )

    const error = (await createProposal(
      { summary: '', start: '', end: '' },
      { fetchImpl: fetchMock },
    ).catch((caught: ApiError) => caught)) as ApiError

    expect(error.isValidation).toBe(true)
    expect(Object.keys(error.errors).sort()).toEqual(['end', 'start', 'summary'])
  })

  it('lists proposals with and without a status', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, [proposal]))

    await listProposals(null, { fetchImpl: fetchMock })
    await listProposals('proposed', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/calendar/proposals')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/calendar/proposals?status=proposed')
  })

  it('reads and updates one proposal', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, proposal))
      .mockResolvedValueOnce(jsonResponse(200, { ...proposal, summary: 'Edited' }))

    await getProposal(proposal.id, { fetchImpl: fetchMock })
    const updated = await updateProposal(
      proposal.id,
      {
        summary: 'Edited',
        description: null,
        location: null,
        start: proposal.start,
        end: proposal.end,
      },
      { fetchImpl: fetchMock },
    )

    expect(fetchMock.mock.calls[0][0]).toBe(`/api/calendar/proposals/${proposal.id}`)
    const [url, init] = fetchMock.mock.calls[1] as [string, RequestInit]
    expect(url).toBe(`/api/calendar/proposals/${proposal.id}`)
    expect(init.method).toBe('PUT')
    expect(JSON.parse(String(init.body))).toEqual({
      summary: 'Edited',
      description: null,
      location: null,
      start: proposal.start,
      end: proposal.end,
    })
    expect(updated.summary).toBe('Edited')
  })

  it('keeps a plain 409 (not proposed any more) as a conflict', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, { title: 'Proposal is not proposed.', status: 409, detail: 'Already decided.' }),
    )

    const error = (await updateProposal(
      proposal.id,
      { summary: 'x', start: proposal.start, end: proposal.end },
      { fetchImpl: fetchMock },
    ).catch((caught: ApiError) => caught)) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.name).toBe('ApiError')
    expect(error.status).toBe(409)
    expect(isCalendarPermissionMissing(error)).toBe(false)
  })

  it('surfaces the missing Calendar scope as its own typed error', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'Calendar permission is missing.',
        status: 409,
        detail: 'Reconnect Google to allow Calendar.',
        type: 'https://personal-executive.local/problems/calendar_permission_missing',
        code: 'calendar_permission_missing',
      }),
    )

    const error = await getDay('2026-03-29', { fetchImpl: fetchMock }).catch((caught: unknown) => caught)

    expect(isCalendarPermissionMissing(error)).toBe(true)
    expect((error as ApiError).name).toBe('CalendarPermissionMissingError')
    expect((error as ApiError).status).toBe(409)
    expect((error as ApiError).code).toBe('calendar_permission_missing')
  })

  it('recognizes the code even when only the problem type carries it', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'Calendar permission is missing.',
        status: 409,
        type: 'https://personal-executive.local/problems/calendar_permission_missing',
      }),
    )

    const error = await getWeek('2026-03-30', { fetchImpl: fetchMock }).catch((caught: unknown) => caught)

    expect(isCalendarPermissionMissing(error)).toBe(true)
  })

  it('approves once and keeps the honest answer of the server', async () => {
    const decision = {
      id: proposal.id,
      status: 'created',
      googleEventId: 'abc123',
      htmlLink: 'https://www.google.com/calendar/event?eid=abc123',
      errorCode: null,
      message: 'Event created in your Google Calendar. No invitations were sent.',
    }
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, decision))

    const result = await approveProposal(proposal.id, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe(`/api/calendar/proposals/${proposal.id}/approve`)
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(result).toEqual(decision)
  })

  it('keeps a failed approve as a 200 body with its error code', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(200, {
        id: proposal.id,
        status: 'failed',
        googleEventId: null,
        htmlLink: null,
        errorCode: 'calendar_500',
        message: 'The event was not created in Google Calendar.',
      }),
    )

    const result = await approveProposal(proposal.id, { fetchImpl: fetchMock })

    expect(result.status).toBe('failed')
    expect(result.googleEventId).toBeNull()
    expect(result.errorCode).toBe('calendar_500')
  })

  it('rejects a proposal with a POST', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(200, {
        id: proposal.id,
        status: 'rejected',
        googleEventId: null,
        htmlLink: null,
        errorCode: null,
        message: 'The event was rejected. Nothing was created in Google Calendar.',
      }),
    )

    const result = await rejectProposal(proposal.id, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe(`/api/calendar/proposals/${proposal.id}/reject`)
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(result.status).toBe('rejected')
  })
})
