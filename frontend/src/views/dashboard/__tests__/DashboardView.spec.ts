import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia, setActivePinia } from 'pinia'
import DashboardView from '../DashboardView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  AiUnavailableError,
  approveSuggestion,
  createBlockProposal,
  createPlan,
  getBriefing,
  getLatestPlan,
  getSummary,
  rejectSuggestion,
  type DailyPlanResponse,
  type DashboardBriefingResponse,
  type DashboardSummaryResponse,
} from '../../../services/dashboardApi'
import {
  createConversation,
  getAssistantStatus,
  listConversations,
  sendMessage,
  type Conversation,
} from '../../../services/assistantApi'
import { useSyncStore } from '../../../stores/sync'

vi.mock('../../../services/dashboardApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/dashboardApi')>()
  return {
    ...actual,
    getBriefing: vi.fn(),
    getSummary: vi.fn(),
    createPlan: vi.fn(),
    getLatestPlan: vi.fn(),
    approveSuggestion: vi.fn(),
    rejectSuggestion: vi.fn(),
    createBlockProposal: vi.fn(),
  }
})

// The command bar creates a conversation and sends the message through the assistant store.
vi.mock('../../../services/assistantApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/assistantApi')>()
  return {
    ...actual,
    getAssistantStatus: vi
      .fn()
      .mockResolvedValue({ configured: true, model: 'subq-savant-1.4', reason: null }),
    listConversations: vi.fn().mockResolvedValue([]),
    createConversation: vi.fn(),
    sendMessage: vi.fn(),
  }
})

const HOSTILE = '<img src=x onerror=alert(1)> <script>alert(2)</script>'

const TASK_ID = '11111111-1111-1111-1111-111111111111'
const SUGGESTION_PRIORITY = '55555555-5555-5555-5555-555555555551'
const SUGGESTION_DUE = '55555555-5555-5555-5555-555555555552'
const SUGGESTION_STATUS = '55555555-5555-5555-5555-555555555553'
const CONVERSATION_ID = '99999999-9999-9999-9999-999999999999'

function makeBriefing(overrides: Partial<DashboardBriefingResponse> = {}): DashboardBriefingResponse {
  return {
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    generatedAt: '2026-12-08T09:00:00+01:00',
    tasks: {
      sections: {
        overdue: [
          {
            id: TASK_ID,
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
      events: [
        {
          id: 'evt1',
          summary: 'Standup',
          location: null,
          start: '2026-12-08T10:00:00+01:00',
          end: '2026-12-08T10:30:00+01:00',
          allDay: false,
          busy: true,
          status: 'confirmed',
          myResponseStatus: 'accepted',
          htmlLink: null,
          conflictIds: [],
        },
      ],
      busy: [{ start: '2026-12-08T10:00:00+01:00', end: '2026-12-08T10:30:00+01:00' }],
      allDayEventCount: 1,
      freeSlots: [{ start: '2026-12-08T11:00:00+01:00', end: '2026-12-08T12:00:00+01:00' }],
    },
    ...overrides,
  }
}

function makeSummary(overrides: Partial<DashboardSummaryResponse> = {}): DashboardSummaryResponse {
  return {
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    generatedAt: '2026-12-08T09:00:00+01:00',
    completed: [
      { id: 'c1', title: 'Send invoice', priority: 'medium', dueDate: null, status: 'done' },
    ],
    created: [],
    stillOverdue: [
      { id: TASK_ID, title: 'Write the report', priority: 'high', dueDate: '2026-12-01', status: 'todo' },
    ],
    calendar: { state: 'ok', eventCount: 3, busyMinutes: 150 },
    ...overrides,
  }
}

function makePlan(overrides: Partial<DailyPlanResponse> = {}): DailyPlanResponse {
  return {
    id: '44444444-4444-4444-4444-444444444444',
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    model: 'subq-savant-1.4',
    summary: 'Write the report first.',
    blocks: [
      {
        taskId: TASK_ID,
        taskTitle: 'Write the report',
        start: '2026-12-08T11:00:00+01:00',
        end: '2026-12-08T12:00:00+01:00',
        reason: 'The morning is free.',
        proposalId: null,
        proposalStatus: null,
      },
    ],
    suggestions: [
      {
        id: SUGGESTION_PRIORITY,
        kind: 'setPriority',
        taskId: TASK_ID,
        taskTitle: 'Write the report',
        value: 'High',
        reason: 'It is overdue.',
        status: 'proposed',
      },
      {
        id: SUGGESTION_DUE,
        kind: 'setDueDate',
        taskId: TASK_ID,
        taskTitle: 'Write the report',
        value: '2026-12-10',
        reason: 'A realistic date.',
        status: 'proposed',
      },
      {
        id: SUGGESTION_STATUS,
        kind: 'setStatus',
        taskId: TASK_ID,
        taskTitle: 'Write the report',
        value: 'InProgress',
        reason: 'Start now.',
        status: 'proposed',
      },
    ],
    assumptions: ['The afternoon stays free.'],
    droppedCount: 2,
    facts: makeBriefing(),
    ...overrides,
  }
}

let pinia: ReturnType<typeof createPinia>

async function mountAt(path = '/dashboard') {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(DashboardView, { global: { plugins: [router, pinia] } })
  await flushPromises()
  return { wrapper, router }
}

describe('DashboardView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    localStorage.clear()
    pinia = createPinia()
    setActivePinia(pinia)
    vi.mocked(getBriefing).mockResolvedValue(makeBriefing())
    vi.mocked(getSummary).mockResolvedValue(makeSummary())
    vi.mocked(getLatestPlan).mockResolvedValue(null)
  })

  // Kept (was "renders the three sections…"): the exact D-014 labels, and the facts.
  it('renders the labelled sections and the facts', async () => {
    vi.mocked(getLatestPlan).mockResolvedValue(makePlan())
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    expect(wrapper.text()).toContain('From your data')
    expect(wrapper.text()).toContain('AI suggestion')
    expect(wrapper.text()).toContain('Assumptions the AI made')

    // The KPI row carries the briefing numbers (the old "1 overdue" counts line).
    expect(wrapper.find('[data-testid="kpi-overdue"]').text()).toContain('1')
    expect(wrapper.find('[data-testid="calendar-strip"]').text()).toContain('Standup')
  })

  // Kept: no plan -> no plan card body, the empty state offers the generate button.
  it('shows the empty plan state when none exists', async () => {
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    expect(wrapper.find('[data-testid="plan-timeline"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="generate-plan"]').text()).toContain('Generate plan')
    expect(wrapper.find('[data-testid="plan-empty"]').exists()).toBe(true)
    expect(getLatestPlan).toHaveBeenCalledWith('2026-12-08')
  })

  // Changed in R-02b (B-009): the task titles link to the task again, in the fact lists too.
  it('shows the overdue count and the task title of the summary, linked to the task', async () => {
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    expect(wrapper.find('[data-testid="kpi-overdue"]').text()).toContain('1')
    expect(wrapper.find('[data-testid="summary-completed-titles"]').text()).toContain('Send invoice')
    const link = wrapper.find(`a[href="/tasks/${TASK_ID}/edit"]`)
    expect(link.exists()).toBe(true)
    expect(link.text()).toBe('Write the report')
  })

  // Kept: calendar ok -> the event list, the labels and the free/busy bar.
  it('shows events and free/busy time when the calendar is ok', async () => {
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    const strip = wrapper.find('[data-testid="calendar-strip"]')
    expect(strip.find('[data-testid="calendar-events"]').text()).toContain('10:00-10:30')
    expect(strip.find('[data-testid="calendar-events"]').text()).toContain('Standup')
    expect(strip.find('[data-testid="strip-label-0"]').text()).toBe('Busy 10:00–10:30')
    expect(strip.find('[data-testid="strip-label-1"]').text()).toBe('Free 11:00–12:00')
    expect(strip.find('[data-testid="calendar-all-day"]').text()).toContain('1')
  })

  // Kept: the three calendar-state notes with the link rule.
  it.each([
    ['notConnected', 'calendar-not-connected', 'Google is not connected.', true],
    ['permissionMissing', 'calendar-permission-missing', 'Calendar is not allowed yet.', true],
    ['unavailable', 'calendar-unavailable', 'Calendar could not be read right now.', false],
  ] as const)('shows the %s calendar note (facts still shown)', async (state, testId, text, hasLink) => {
    vi.mocked(getBriefing).mockResolvedValue(
      makeBriefing({
        calendar: { state, events: [], busy: [], allDayEventCount: 0, freeSlots: [] },
      }),
    )
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    const note = wrapper.find(`[data-testid="${testId}"]`)
    expect(note.exists()).toBe(true)
    expect(note.text()).toContain(text)
    expect(note.find('a').exists()).toBe(hasLink)
    if (hasLink) {
      expect(note.find('a').attributes('href')).toBe('/settings/google')
    }
    expect(wrapper.find('[data-testid="kpi-overdue"]').text()).toContain('1')
  })

  // Kept: generating, then success (summary, blocks, suggestions, assumptions).
  it('generates a plan with a busy state, then shows summary, blocks, suggestions and assumptions', async () => {
    let resolvePlan: (value: DailyPlanResponse) => void = () => {}
    vi.mocked(createPlan).mockImplementation(() => new Promise((resolve) => (resolvePlan = resolve)))
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find('[data-testid="generate-plan"]').trigger('click')

    expect(wrapper.find('[data-testid="plan-generating"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="generate-plan"]').attributes('disabled')).toBeDefined()

    resolvePlan(makePlan())
    await flushPromises()

    expect(createPlan).toHaveBeenCalledWith('2026-12-08')
    expect(wrapper.find('[data-testid="plan-summary"]').text()).toBe('Write the report first.')
    expect(wrapper.find('[data-testid="plan-block-0"] [data-testid="block-time-0"]').text()).toBe(
      '→ 12:00',
    )
    expect(wrapper.find('[data-testid="block-reason-0"]').text()).toBe('The morning is free.')
    expect(wrapper.findAll('[data-testid^="suggestion-5"]').length).toBeGreaterThanOrEqual(3)
    expect(wrapper.find('[data-testid="plan-assumptions"]').text()).toContain(
      'Assumptions the AI made (1)',
    )
    expect(wrapper.find('[data-testid="plan-meta"]').text()).toContain('subq-savant-1.4')
    expect(wrapper.find('[data-testid="replace-note"]').text()).toBe(
      'A new plan replaces the open suggestions of the previous one.',
    )
  })

  // Kept: the 502 text.
  it('shows the 502 message when the AI answer could not be read', async () => {
    vi.mocked(createPlan).mockRejectedValue(new ApiError('bad answer', { status: 502 }))
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find('[data-testid="generate-plan"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="plan-generate-error"]').text()).toContain(
      'The AI answer could not be read',
    )
  })

  // Kept: the 503 text.
  it('shows the 503 message when the AI is not configured or unavailable', async () => {
    vi.mocked(createPlan).mockRejectedValue(new AiUnavailableError(new ApiError('down', { status: 503 })))
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find('[data-testid="generate-plan"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="plan-generate-error"]').text()).toContain(
      'AI not configured or unavailable',
    )
  })

  // Mandatory 5: approve -> applied banner from the server response, then a refresh and markStale.
  it('shows the applied banner from the server response and refreshes after an approve', async () => {
    vi.mocked(getLatestPlan).mockResolvedValue(makePlan())
    vi.mocked(approveSuggestion).mockResolvedValue({
      id: SUGGESTION_PRIORITY,
      status: 'applied',
      errorCode: null,
      message: 'Change applied to the task.',
    })
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')
    vi.mocked(getBriefing).mockClear()
    vi.mocked(getLatestPlan).mockClear()

    await wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_PRIORITY}"]`).trigger('click')
    await flushPromises()

    const banner = wrapper.find(`[data-testid="suggestion-applied-${SUGGESTION_PRIORITY}"]`)
    expect(banner.text()).toBe('✓ Applied: Change applied to the task.')
    expect(getBriefing).toHaveBeenCalledWith('2026-12-08')
    expect(getLatestPlan).toHaveBeenCalledWith('2026-12-08')
    const sync = useSyncStore()
    expect(sync.isStale('tasks')).toBe(true)
    expect(sync.isStale('plan')).toBe(true)
  })

  // Mandatory 5: not applied -> the code.
  it('shows the code of a failed approve, never Applied', async () => {
    vi.mocked(getLatestPlan).mockResolvedValue(makePlan())
    vi.mocked(approveSuggestion).mockResolvedValue({
      id: SUGGESTION_PRIORITY,
      status: 'failed',
      errorCode: 'task_not_found',
      message: 'The change was not applied to the task.',
    })
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_PRIORITY}"]`).trigger('click')
    await flushPromises()

    expect(wrapper.find(`[data-testid="suggestion-not-applied-${SUGGESTION_PRIORITY}"]`).text()).toBe(
      'Not applied: task_not_found',
    )
    expect(wrapper.find(`[data-testid="suggestion-applied-${SUGGESTION_PRIORITY}"]`).exists()).toBe(false)
  })

  // Mandatory 5: reject.
  it('shows Rejected after a reject and no buttons', async () => {
    vi.mocked(getLatestPlan).mockResolvedValue(makePlan())
    vi.mocked(rejectSuggestion).mockResolvedValue({
      id: SUGGESTION_PRIORITY,
      status: 'rejected',
      errorCode: null,
      message: 'The suggestion was rejected. Nothing changed in your tasks.',
    })
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find(`[data-testid="suggestion-reject-${SUGGESTION_PRIORITY}"]`).trigger('click')
    await flushPromises()

    expect(wrapper.find(`[data-testid="suggestion-rejected-${SUGGESTION_PRIORITY}"]`).text()).toBe(
      'Rejected',
    )
    expect(wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_PRIORITY}"]`).exists()).toBe(false)
  })

  // Mandatory (R-02b): a suggestion already decided on the server is a banner on page load,
  // not a card, and the count excludes it.
  it('renders the suggestions loaded as decided as one-line banners and does not count them', async () => {
    const plan = makePlan()
    vi.mocked(getLatestPlan).mockResolvedValue(
      makePlan({
        suggestions: [
          { ...plan.suggestions[0], status: 'applied' },
          { ...plan.suggestions[1], status: 'rejected' },
          { ...plan.suggestions[2], status: 'superseded' },
        ],
      }),
    )
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    const applied = wrapper.find(`[data-testid="suggestion-applied-${SUGGESTION_PRIORITY}"]`)
    expect(applied.text()).toBe('✓ Applied: Set priority → High · Write the report')
    expect(wrapper.find(`[data-testid="suggestion-rejected-${SUGGESTION_DUE}"]`).text()).toBe(
      'Rejected',
    )
    expect(wrapper.find(`[data-testid="suggestion-superseded-${SUGGESTION_STATUS}"]`).text()).toBe(
      'Superseded by a newer plan',
    )

    // No full card with "Status:" and no approve button for a decided suggestion.
    expect(wrapper.text()).not.toContain('Status: applied')
    expect(wrapper.find(`[data-testid="suggestion-${SUGGESTION_PRIORITY}"]`).exists()).toBe(false)
    expect(wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_PRIORITY}"]`).exists()).toBe(false)
    // The count and the card list only show the open ones (none here).
    expect(wrapper.find('[data-testid="approval-count"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="approval-count-line"]').text()).toBe('0 changes await approval')
    expect(wrapper.find('[data-testid="approval-decided"]').text()).toContain('Decided today')
  })

  // Mandatory 5: nothing applied before the response.
  it('shows nothing as applied before the approve response arrives', async () => {
    vi.mocked(getLatestPlan).mockResolvedValue(makePlan())
    let resolveApprove: (value: { id: string; status: 'applied'; errorCode: null; message: string }) => void =
      () => {}
    vi.mocked(approveSuggestion).mockImplementation(
      () => new Promise((resolve) => (resolveApprove = resolve)),
    )
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_PRIORITY}"]`).trigger('click')
    await flushPromises()

    expect(wrapper.find(`[data-testid="suggestion-applied-${SUGGESTION_PRIORITY}"]`).exists()).toBe(false)
    expect(wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_PRIORITY}"]`).exists()).toBe(true)

    resolveApprove({ id: SUGGESTION_PRIORITY, status: 'applied', errorCode: null, message: 'Applied.' })
    await flushPromises()

    expect(wrapper.find(`[data-testid="suggestion-applied-${SUGGESTION_PRIORITY}"]`).exists()).toBe(true)
  })

  // Mandatory 6: the command bar creates a conversation, sends and navigates.
  it('creates a conversation, sends the command and opens it in /assistant', async () => {
    vi.mocked(createConversation).mockResolvedValue({
      id: CONVERSATION_ID,
      title: 'New conversation',
      createdAtUtc: '2026-12-08T09:00:00Z',
      updatedAtUtc: '2026-12-08T09:00:00Z',
      messages: [],
      actions: [],
    } satisfies Conversation)
    vi.mocked(sendMessage).mockResolvedValue({
      userMessage: {
        id: 'm1',
        sequence: 1,
        role: 'user',
        content: 'Plan my day',
        toolCalls: null,
        toolCallId: null,
        createdAtUtc: '2026-12-08T09:00:01Z',
      },
      assistantMessage: {
        id: 'm2',
        sequence: 2,
        role: 'assistant',
        content: 'Here is the plan.',
        toolCalls: null,
        toolCallId: null,
        createdAtUtc: '2026-12-08T09:00:02Z',
      },
      assistantMessages: [],
      actions: [],
    })
    const { wrapper, router } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find('[data-testid="command-input"]').setValue('Plan my day')
    await wrapper.find('[data-testid="command-bar"]').trigger('submit')
    await flushPromises()

    expect(createConversation).toHaveBeenCalledTimes(1)
    expect(sendMessage).toHaveBeenCalledWith(CONVERSATION_ID, 'Plan my day')
    expect(router.currentRoute.value.fullPath).toBe(`/assistant/${CONVERSATION_ID}`)
  })

  // Mandatory 6: an empty command does nothing.
  it('does nothing on an empty command', async () => {
    const { wrapper, router } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find('[data-testid="command-bar"]').trigger('submit')
    await flushPromises()

    expect(createConversation).not.toHaveBeenCalled()
    expect(router.currentRoute.value.path).toBe('/dashboard')
  })

  // Mandatory 6: the send error is inline.
  it('shows a failed command inline', async () => {
    vi.mocked(createConversation).mockRejectedValue(
      new ApiError('The assistant is unavailable.', { status: 503 }),
    )
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find('[data-testid="command-input"]').setValue('Plan my day')
    await wrapper.find('[data-testid="command-bar"]').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="command-error"]').text()).toContain(
      'The assistant is temporarily unavailable.',
    )
  })

  // Mandatory 1: the name prompt and the greeting it changes.
  it('saves the name from the prompt and greets with it', async () => {
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    expect(wrapper.find('[data-testid="name-prompt"]').exists()).toBe(true)

    await wrapper.find('[data-testid="name-prompt-input"]').setValue('  Alex  ')
    await wrapper.find('[data-testid="name-prompt"] form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="name-prompt"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="header-greeting"]').text()).toMatch(/^Good (morning|afternoon|evening), Alex\.$/)
  })

  // Mandatory 9: the view renders in each of the three themes (data-theme set).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    expect(document.documentElement.dataset.theme).toBe(theme)
    expect(wrapper.find('[data-testid="dashboard-view"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="header-greeting"]').exists()).toBe(true)

    delete document.documentElement.dataset.theme
  })

  // Kept: hostile text stays literal.
  it('renders a hostile task title and AI reason/assumption literally', async () => {
    vi.mocked(getBriefing).mockResolvedValue(
      makeBriefing({
        tasks: {
          sections: {
            overdue: [
              { id: TASK_ID, title: HOSTILE, priority: 'high', dueDate: '2026-12-01', status: 'todo' },
            ],
            dueToday: [],
            highPriority: [],
            inProgress: [],
          },
          counts: { overdue: 1, dueToday: 0, open: 1 },
        },
      }),
    )
    vi.mocked(getLatestPlan).mockResolvedValue(
      makePlan({
        blocks: [{ ...makePlan().blocks[0], reason: HOSTILE }],
        assumptions: [HOSTILE],
      }),
    )
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    expect(wrapper.find('[data-testid="block-reason-0"]').text()).toBe(HOSTILE)
    expect(wrapper.find('[data-testid="plan-assumptions"]').text()).toContain('Assumptions the AI made (1)')
    expect(wrapper.text()).toContain('Send invoice')
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  // Kept: the date controls write the URL and reload everything.
  it('navigates by date through the URL and reloads briefing, summary and latest plan', async () => {
    const { wrapper, router } = await mountAt('/dashboard?date=2026-12-08')
    vi.mocked(getBriefing).mockClear()
    vi.mocked(getSummary).mockClear()
    vi.mocked(getLatestPlan).mockClear()

    await wrapper.find('[aria-label="Next day"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.query.date).toBe('2026-12-09')
    expect(getBriefing).toHaveBeenLastCalledWith('2026-12-09')
    expect(getSummary).toHaveBeenLastCalledWith('2026-12-09')
    expect(getLatestPlan).toHaveBeenLastCalledWith('2026-12-09')

    await wrapper.find('[aria-label="Previous day"]').trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.query.date).toBe('2026-12-08')

    await wrapper.find('[data-testid="date-stepper-today"]').trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.query.date).toBeUndefined()
    expect(getBriefing).toHaveBeenLastCalledWith(null)
  })

  // Kept: the date picker writes the URL.
  it('writes the date picker value to the URL', async () => {
    const { wrapper, router } = await mountAt('/dashboard?date=2026-12-08')

    await wrapper.find('[data-testid="dashboard-date"]').setValue('2026-12-15')
    await flushPromises()

    expect(router.currentRoute.value.query.date).toBe('2026-12-15')
    expect(getSummary).toHaveBeenLastCalledWith('2026-12-15')
  })

  // Kept (summary counts, titles, events and busy time), now in the summary bar.
  it('shows the summary of the day with counts, titles, events and busy time', async () => {
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    const summary = wrapper.find('[data-testid="summary-section"]')
    expect(summary.find('[data-testid="summary-completed-titles"]').text()).toContain('Send invoice')
    expect(summary.find('[data-testid="summary-overdue"]').text()).toBe('1')
    expect(summary.find('[data-testid="summary-calendar"]').text()).toContain('3 events')
    expect(summary.find('[data-testid="summary-calendar"]').text()).toContain('2 h 30 min busy')
  })

  // Mandatory 4 at view level: a block that already has a proposal shows its status and link.
  it('shows the proposal status and link of a plan block that has one', async () => {
    vi.mocked(getLatestPlan).mockResolvedValue(
      makePlan({
        blocks: [
          {
            ...makePlan().blocks[0],
            proposalId: '33333333-3333-3333-3333-333333333333',
            proposalStatus: 'proposed',
          },
        ],
      }),
    )
    const { wrapper } = await mountAt('/dashboard?date=2026-12-08')

    expect(wrapper.find('[data-testid="block-proposal-status-0"]').text()).toBe('Proposed')
    expect(wrapper.find('[data-testid="block-proposal-link-0"]').attributes('href')).toBe(
      '/calendar/proposals/33333333-3333-3333-3333-333333333333',
    )
    expect(wrapper.find('[data-testid="block-propose-0"]').exists()).toBe(false)
  })
})
