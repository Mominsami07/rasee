import { describe, expect, it, vi } from 'vitest'
import { ApiError } from '../http'
import {
  AiAnswerUnreadableError,
  AiUnavailableError,
  BlockAlreadyProposedError,
  PlanSupersededError,
  SuggestionAlreadyDecidedError,
  approveSuggestion,
  createBlockProposal,
  createPlan,
  getBriefing,
  getLatestPlan,
  getPlan,
  getSummary,
  isAlreadyDecided,
  isBlockAlreadyProposed,
  isPlanSuperseded,
  rejectSuggestion,
  type DailyPlanResponse,
  type DashboardBriefingResponse,
} from '../dashboardApi'

function jsonResponse(status: number, body: unknown): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as unknown as Response
}

const briefing: DashboardBriefingResponse = {
  date: '2026-12-08',
  timeZone: 'Europe/Berlin',
  generatedAt: '2026-12-08T09:00:00+01:00',
  tasks: {
    sections: { overdue: [], dueToday: [], highPriority: [], inProgress: [] },
    counts: { overdue: 0, dueToday: 0, open: 0 },
  },
  calendar: {
    state: 'ok',
    events: [],
    busy: [],
    allDayEventCount: 0,
    freeSlots: [],
  },
}

const plan: DailyPlanResponse = {
  id: '44444444-4444-4444-4444-444444444444',
  date: '2026-12-08',
  timeZone: 'Europe/Berlin',
  model: 'subq-savant-1.4',
  summary: 'Focus on the report this morning.',
  blocks: [
    {
      taskId: '11111111-1111-1111-1111-111111111111',
      taskTitle: 'Write the report',
      start: '2026-12-08T09:00:00+01:00',
      end: '2026-12-08T10:00:00+01:00',
      reason: 'Morning focus.',
      proposalId: null,
      proposalStatus: null,
    },
  ],
  suggestions: [
    {
      id: '55555555-5555-5555-5555-555555555555',
      kind: 'setPriority',
      taskId: '11111111-1111-1111-1111-111111111111',
      taskTitle: 'Write the report',
      value: 'High',
      reason: 'Due soon.',
      status: 'proposed',
    },
  ],
  assumptions: ['The afternoon stays free.'],
  droppedCount: 1,
  facts: briefing,
}

describe('dashboardApi reads', () => {
  it('reads the briefing with and without a date', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, briefing))

    const result = await getBriefing('2026-12-08', { fetchImpl: fetchMock })
    await getBriefing(null, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/dashboard/briefing?date=2026-12-08')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('GET')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/dashboard/briefing')
    expect(result.timeZone).toBe('Europe/Berlin')
    expect(result.calendar.state).toBe('ok')
  })

  it('reads the summary and encodes the date', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(200, {
        ...briefing,
        completed: [],
        created: [],
        stillOverdue: [],
        calendar: { state: 'notConnected', eventCount: 0, busyMinutes: 0 },
      }),
    )

    await getSummary('2026-12-08', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/dashboard/summary?date=2026-12-08')
  })

  it('creates a plan with a POST body', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, plan))

    const created = await createPlan('2026-12-08', { fetchImpl: fetchMock })

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/dashboard/plans')
    expect(init.method).toBe('POST')
    expect(JSON.parse(String(init.body))).toEqual({ date: '2026-12-08' })
    expect(created.suggestions[0].kind).toBe('setPriority')
  })

  it('sends a null date when none is given', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, plan))

    await createPlan(null, { fetchImpl: fetchMock })

    expect(JSON.parse(String(fetchMock.mock.calls[0][1]?.body))).toEqual({ date: null })
  })

  it('reports every field error of a 400 at once', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: {
          date: ['A plan cannot be made for a past date.'],
          body: ['Request body must be valid JSON.'],
        },
      }),
    )

    const error = (await createPlan('2020-01-01', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.isValidation).toBe(true)
    expect(Object.keys(error.errors).sort()).toEqual(['body', 'date'])
  })

  it('reads the latest plan and turns a 404 into null', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, plan))
      .mockResolvedValueOnce(
        jsonResponse(404, { title: 'Daily plan not found.', status: 404, detail: 'No plan yet.' }),
      )

    await expect(getLatestPlan('2026-12-08', { fetchImpl: fetchMock })).resolves.toEqual(plan)
    await expect(getLatestPlan('2026-12-09', { fetchImpl: fetchMock })).resolves.toBeNull()

    expect(fetchMock.mock.calls[0][0]).toBe('/api/dashboard/plans/latest?date=2026-12-08')
  })

  it('keeps a non-404 failure of the latest plan as an error', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(jsonResponse(500, { title: 'Server error.', status: 500 }))

    const error = (await getLatestPlan('2026-12-08', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(500)
  })

  it('reads one plan by its encoded id', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, plan))

    await getPlan('a/b', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/dashboard/plans/a%2Fb')
  })
})

describe('dashboardApi suggestions', () => {
  it('approves and rejects with a POST', async () => {
    const decided = {
      id: '55555555-5555-5555-5555-555555555555',
      status: 'applied',
      errorCode: null,
      message: 'Change applied to the task.',
    }
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, decided))
      .mockResolvedValueOnce(jsonResponse(200, { ...decided, status: 'rejected' }))

    const approved = await approveSuggestion('s1', { fetchImpl: fetchMock })
    const rejected = await rejectSuggestion('s1', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/dashboard/suggestions/s1/approve')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/dashboard/suggestions/s1/reject')
    expect(approved.status).toBe('applied')
    expect(rejected.status).toBe('rejected')
  })

  it('types a 409 as already decided', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'Suggestion is not proposed.',
        status: 409,
        detail: 'The suggestion was already decided or superseded; it cannot be decided again.',
      }),
    )

    const error = await approveSuggestion('s1', { fetchImpl: fetchMock }).catch(
      (caught: unknown) => caught,
    )

    expect(isAlreadyDecided(error)).toBe(true)
    expect((error as ApiError).status).toBe(409)
    expect((error as ApiError).name).toBe('SuggestionAlreadyDecidedError')
  })

  it('types a 502 as an unreadable AI answer', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(502, { title: 'The AI answer could not be read', status: 502 }),
    )

    const error = await createPlan('2026-12-08', { fetchImpl: fetchMock }).catch(
      (caught: unknown) => caught,
    )

    expect(error).toBeInstanceOf(AiAnswerUnreadableError)
    expect((error as ApiError).message).toBe('The AI answer could not be read')
    expect((error as ApiError).status).toBe(502)
  })

  it('types a 503 as AI unavailable', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(503, { title: 'AI assistant is not configured.', status: 503 }),
    )

    const error = await createPlan('2026-12-08', { fetchImpl: fetchMock }).catch(
      (caught: unknown) => caught,
    )

    expect(error).toBeInstanceOf(AiUnavailableError)
    expect((error as ApiError).message).toBe('AI not configured or unavailable')
    expect((error as ApiError).status).toBe(503)
  })

  it('keeps other failures as plain ApiErrors', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(404, { title: 'Suggestion not found.', status: 404 }),
    )

    const error = await approveSuggestion('gone', { fetchImpl: fetchMock }).catch(
      (caught: unknown) => caught,
    )

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).name).toBe('ApiError')
    expect(isAlreadyDecided(error)).toBe(false)
  })
})

describe('dashboardApi block proposals', () => {
  const proposal = {
    id: '33333333-3333-3333-3333-333333333333',
    summary: 'Focus: Write the report',
    description: 'Planned with the Personal Executive Agent daily plan.',
    location: null,
    start: '2026-12-08T11:00:00+01:00',
    end: '2026-12-08T12:00:00+01:00',
    timeZone: 'Europe/Berlin',
    status: 'proposed',
    googleEventId: null,
    htmlLink: null,
    errorCode: null,
    source: 'planner',
    createdAt: '2026-12-08T09:00:00+01:00',
    updatedAt: '2026-12-08T09:00:00+01:00',
    conflictsWith: [],
    conflictCheck: 'checked',
  }

  it('posts to the block proposal endpoint and returns the proposal', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, proposal))

    const created = await createBlockProposal('plan/1', 2, { fetchImpl: fetchMock })

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/dashboard/plans/plan%2F1/blocks/2/proposal')
    expect(init.method).toBe('POST')
    expect(init.body).toBeUndefined()
    expect(created.id).toBe(proposal.id)
  })

  it('types a 409 block_already_proposed and keeps the returned proposal id', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'The plan block already has a proposal.',
        status: 409,
        code: 'block_already_proposed',
        proposalId: '33333333-3333-3333-3333-333333333333',
      }),
    )

    const error = await createBlockProposal('plan-1', 0, { fetchImpl: fetchMock }).catch(
      (caught: unknown) => caught,
    )

    expect(isBlockAlreadyProposed(error)).toBe(true)
    expect((error as BlockAlreadyProposedError).proposalId).toBe(
      '33333333-3333-3333-3333-333333333333',
    )
    expect(isPlanSuperseded(error)).toBe(false)
  })

  it('reads block_already_proposed from the type URI too, with a null id when missing', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'The plan block already has a proposal.',
        status: 409,
        type: 'https://rasee.local/problems/block_already_proposed',
      }),
    )

    const error = await createBlockProposal('plan-1', 0, { fetchImpl: fetchMock }).catch(
      (caught: unknown) => caught,
    )

    expect(isBlockAlreadyProposed(error)).toBe(true)
    expect((error as BlockAlreadyProposedError).proposalId).toBeNull()
  })

  it('types a 409 plan_superseded', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'The daily plan is superseded.',
        status: 409,
        code: 'plan_superseded',
      }),
    )

    const error = await createBlockProposal('plan-1', 0, { fetchImpl: fetchMock }).catch(
      (caught: unknown) => caught,
    )

    expect(isPlanSuperseded(error)).toBe(true)
    expect(isBlockAlreadyProposed(error)).toBe(false)
  })

  it('keeps a 400 as a plain ApiError with every field error', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { start: ['The block already started.'] },
      }),
    )

    const error = await createBlockProposal('plan-1', 0, { fetchImpl: fetchMock }).catch(
      (caught: unknown) => caught,
    )

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).isValidation).toBe(true)
    expect((error as ApiError).errors.start).toEqual(['The block already started.'])
  })
})
