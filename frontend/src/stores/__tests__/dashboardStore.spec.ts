import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useDashboardStore } from '../dashboard'
import { ApiError } from '../../services/http'
import {
  SuggestionAlreadyDecidedError,
  approveSuggestion,
  createPlan,
  getBriefing,
  getLatestPlan,
  getSummary,
  rejectSuggestion,
  type DailyPlanResponse,
  type DashboardBriefingResponse,
  type DashboardSummaryResponse,
} from '../../services/dashboardApi'

vi.mock('../../services/dashboardApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../services/dashboardApi')>()
  return {
    ...actual,
    getBriefing: vi.fn(),
    getSummary: vi.fn(),
    createPlan: vi.fn(),
    getLatestPlan: vi.fn(),
    approveSuggestion: vi.fn(),
    rejectSuggestion: vi.fn(),
  }
})

function makeBriefing(overrides: Partial<DashboardBriefingResponse> = {}): DashboardBriefingResponse {
  return {
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    generatedAt: '2026-12-08T09:00:00+01:00',
    tasks: {
      sections: {
        overdue: [
          {
            id: '11111111-1111-1111-1111-111111111111',
            title: 'Write the report',
            priority: 'high',
            dueDate: '2026-12-01',
            status: 'todo',
          },
        ],
        dueToday: [],
        highPriority: [],
        inProgress: [],
      },
      counts: { overdue: 1, dueToday: 0, open: 1 },
    },
    calendar: {
      state: 'ok',
      events: [],
      busy: [],
      allDayEventCount: 0,
      freeSlots: [],
    },
    ...overrides,
  }
}

function makeSummary(overrides: Partial<DashboardSummaryResponse> = {}): DashboardSummaryResponse {
  return {
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    generatedAt: '2026-12-08T09:00:00+01:00',
    completed: [],
    created: [],
    stillOverdue: [],
    calendar: { state: 'ok', eventCount: 0, busyMinutes: 0 },
    ...overrides,
  }
}

const SUGGESTION_ID = '55555555-5555-5555-5555-555555555555'

function makePlan(overrides: Partial<DailyPlanResponse> = {}): DailyPlanResponse {
  return {
    id: '44444444-4444-4444-4444-444444444444',
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    model: 'subq-savant-1.4',
    summary: 'Focus on the report.',
    blocks: [],
    suggestions: [
      {
        id: SUGGESTION_ID,
        kind: 'setPriority',
        taskId: '11111111-1111-1111-1111-111111111111',
        taskTitle: 'Write the report',
        value: 'High',
        reason: 'Due soon.',
        status: 'proposed',
      },
    ],
    assumptions: [],
    droppedCount: 0,
    facts: makeBriefing(),
    ...overrides,
  }
}

describe('useDashboardStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(getBriefing).mockResolvedValue(makeBriefing())
    vi.mocked(getSummary).mockResolvedValue(makeSummary())
    vi.mocked(getLatestPlan).mockResolvedValue(null)
  })

  it('loads the briefing and the summary of a date', async () => {
    const store = useDashboardStore()

    await store.loadFacts('2026-12-08')

    expect(getBriefing).toHaveBeenCalledWith('2026-12-08')
    expect(getSummary).toHaveBeenCalledWith('2026-12-08')
    expect(store.briefing?.tasks.counts.overdue).toBe(1)
    expect(store.summary).not.toBeNull()
    expect(store.briefingError).toBeNull()
    expect(store.briefingLoading).toBe(false)
  })

  it('keeps a briefing error apart from a working summary', async () => {
    vi.mocked(getBriefing).mockRejectedValueOnce(
      new ApiError("'nope' is not a date.", { status: 400, errors: { date: ["'nope' is not a date."] } }),
    )
    const store = useDashboardStore()

    await store.loadFacts('nope')

    expect(store.briefing).toBeNull()
    expect(store.briefingError?.status).toBe(400)
    expect(store.summary).not.toBeNull()
    expect(store.summaryError).toBeNull()
  })

  it('loads the newest plan, and null when there is none', async () => {
    vi.mocked(getLatestPlan).mockResolvedValueOnce(makePlan())
    const store = useDashboardStore()

    await store.loadLatestPlan('2026-12-08')
    expect(store.plan?.summary).toBe('Focus on the report.')
    expect(store.hasPlan).toBe(true)
  })

  it('generates a plan and replaces the shown one', async () => {
    vi.mocked(createPlan).mockResolvedValue(makePlan({ summary: 'A new plan.' }))
    const store = useDashboardStore()

    await store.generate('2026-12-08')

    expect(createPlan).toHaveBeenCalledWith('2026-12-08')
    expect(store.plan?.summary).toBe('A new plan.')
    expect(store.generating).toBe(false)
    expect(store.generateError).toBeNull()
  })

  it('keeps a generate error plainly and the old plan', async () => {
    vi.mocked(getLatestPlan).mockResolvedValueOnce(makePlan())
    vi.mocked(createPlan).mockRejectedValueOnce(new ApiError('AI is unavailable.', { status: 503 }))
    const store = useDashboardStore()
    await store.loadLatestPlan('2026-12-08')

    await store.generate('2026-12-08')

    expect(store.generateError?.status).toBe(503)
    expect(store.plan?.summary).toBe('Focus on the report.')
  })

  it('shows Applied when the approve response says applied', async () => {
    vi.mocked(getLatestPlan).mockResolvedValueOnce(makePlan())
    vi.mocked(approveSuggestion).mockResolvedValue({
      id: SUGGESTION_ID,
      status: 'applied',
      errorCode: null,
      message: 'Change applied to the task.',
    })
    const store = useDashboardStore()
    await store.loadLatestPlan('2026-12-08')

    await store.approve(SUGGESTION_ID)

    expect(store.outcomeOf(SUGGESTION_ID)?.response?.status).toBe('applied')
    expect(store.outcomeOf(SUGGESTION_ID)?.error).toBeNull()
    expect(store.plan?.suggestions[0].status).toBe('applied')
  })

  it('never shows Applied for a failed approve: the error code stays', async () => {
    vi.mocked(getLatestPlan).mockResolvedValueOnce(makePlan())
    vi.mocked(approveSuggestion).mockResolvedValue({
      id: SUGGESTION_ID,
      status: 'failed',
      errorCode: 'task_not_found',
      message: 'The change was not applied to the task.',
    })
    const store = useDashboardStore()
    await store.loadLatestPlan('2026-12-08')

    await store.approve(SUGGESTION_ID)

    expect(store.outcomeOf(SUGGESTION_ID)?.response?.status).toBe('failed')
    expect(store.outcomeOf(SUGGESTION_ID)?.response?.errorCode).toBe('task_not_found')
    expect(store.plan?.suggestions[0].status).toBe('failed')
  })

  it('reloads the plan on a 409 and never shows Applied', async () => {
    vi.mocked(getLatestPlan)
      .mockResolvedValueOnce(makePlan())
      .mockResolvedValueOnce(
        makePlan({ suggestions: [{ ...makePlan().suggestions[0], status: 'applied' }] }),
      )
    vi.mocked(approveSuggestion).mockRejectedValue(
      new SuggestionAlreadyDecidedError(
        new ApiError('Suggestion is not proposed.', { status: 409 }),
      ),
    )
    const store = useDashboardStore()
    await store.loadLatestPlan('2026-12-08')

    await store.approve(SUGGESTION_ID)

    // The stored state is reloaded (the server knows it) and the error is shown next to it.
    expect(getLatestPlan).toHaveBeenCalledTimes(2)
    expect(store.outcomeOf(SUGGESTION_ID)?.error?.status).toBe(409)
    expect(store.outcomeOf(SUGGESTION_ID)?.response).toBeNull()
    expect(store.plan?.suggestions[0].status).toBe('applied')
  })

  it('rejects a suggestion and applies the served status', async () => {
    vi.mocked(getLatestPlan).mockResolvedValueOnce(makePlan())
    vi.mocked(rejectSuggestion).mockResolvedValue({
      id: SUGGESTION_ID,
      status: 'rejected',
      errorCode: null,
      message: 'The suggestion was rejected. Nothing changed in your tasks.',
    })
    const store = useDashboardStore()
    await store.loadLatestPlan('2026-12-08')

    await store.reject(SUGGESTION_ID)

    expect(store.outcomeOf(SUGGESTION_ID)?.response?.status).toBe('rejected')
    expect(store.plan?.suggestions[0].status).toBe('rejected')
  })

  it('ignores a second decision while the first is in flight', async () => {
    vi.mocked(getLatestPlan).mockResolvedValueOnce(makePlan())
    let resolveApprove: (value: { id: string; status: 'applied'; errorCode: null; message: string }) => void =
      () => {}
    vi.mocked(approveSuggestion).mockImplementation(
      () => new Promise((resolve) => (resolveApprove = resolve)),
    )
    const store = useDashboardStore()
    await store.loadLatestPlan('2026-12-08')

    const first = store.approve(SUGGESTION_ID)
    expect(store.outcomeOf(SUGGESTION_ID)?.busy).toBe(true)
    await store.approve(SUGGESTION_ID)
    resolveApprove({ id: SUGGESTION_ID, status: 'applied', errorCode: null, message: 'ok' })
    await first

    expect(approveSuggestion).toHaveBeenCalledTimes(1)
  })
})
