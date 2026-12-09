import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia, setActivePinia } from 'pinia'
import PlanTimeline from '../PlanTimeline.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  BlockAlreadyProposedError,
  PlanSupersededError,
  createBlockProposal,
  type DailyPlanBlockResponse,
  type DashboardTaskSections,
} from '../../../services/dashboardApi'
import { useSyncStore } from '../../../stores/sync'

vi.mock('../../../services/dashboardApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/dashboardApi')>()
  return { ...actual, createBlockProposal: vi.fn() }
})

const PLAN_ID = '44444444-4444-4444-4444-444444444444'
const PROPOSAL_ID = '33333333-3333-3333-3333-333333333333'
const HOSTILE = '<img src=x onerror=alert(1)> <script>alert(2)</script>'

/** The plan is shown for this day; "now" is 10:00 local on it. */
const NOW = new Date('2026-12-08T10:00:00+01:00')

const SECTIONS: DashboardTaskSections = {
  overdue: [
    { id: 'overdue', title: 'Overdue task', priority: 'high', dueDate: '2026-12-01', status: 'todo' },
  ],
  dueToday: [],
  highPriority: [],
  inProgress: [
    { id: 'progress', title: 'In progress task', priority: 'medium', dueDate: null, status: 'inProgress' },
  ],
}

function block(overrides: Partial<DailyPlanBlockResponse> = {}): DailyPlanBlockResponse {
  return {
    taskId: 'other',
    taskTitle: 'Plain task',
    start: '2026-12-08T11:00:00+01:00',
    end: '2026-12-08T12:00:00+01:00',
    reason: 'The morning is free.',
    proposalId: null,
    proposalStatus: null,
    ...overrides,
  }
}

let pinia: ReturnType<typeof createPinia>

async function mountTimeline(blocks: DailyPlanBlockResponse[], sections = SECTIONS) {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/dashboard')
  await router.isReady()
  const wrapper = mount(PlanTimeline, {
    props: {
      planId: PLAN_ID,
      blocks,
      sections,
      planDate: '2026-12-08',
      timeZone: 'Europe/Berlin',
      now: NOW,
    },
    global: { plugins: [router, pinia] },
  })
  return { wrapper, router }
}

describe('PlanTimeline', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    pinia = createPinia()
    setActivePinia(pinia)
  })

  // Mandatory 3: the colour class per state (4 cases).
  it.each([
    ['overdue', 'danger', 'Overdue'],
    ['progress', 'success', 'In progress'],
    ['due-soon', 'warning', 'Due soon'],
    ['other', 'primary', ''],
  ])('gives the block of a %s task the %s tone', async (taskId, tone, pill) => {
    const sections: DashboardTaskSections = {
      ...SECTIONS,
      highPriority: [
        { id: 'due-soon', title: 'Due soon', priority: 'high', dueDate: '2026-12-09', status: 'todo' },
      ],
    }
    const { wrapper } = await mountTimeline([block({ taskId })], sections)

    const card = wrapper.find('[data-testid="plan-block-0"]')
    expect(card.attributes('data-tone')).toBe(tone)
    expect(card.classes()).toContain(`border-l-${tone}`)

    const status = wrapper.find('[data-testid="block-status-0"]')
    if (pill === '') {
      expect(status.exists()).toBe(false)
    } else {
      expect(status.text()).toBe(pill)
    }
  })

  // Mandatory 3: the end-time hint (the start is in the gutter) and the reason.
  it('shows the end time as a hint in mono, the title and the reason', async () => {
    const hostile = block({ reason: HOSTILE })
    const { wrapper } = await mountTimeline([hostile])

    const time = wrapper.find('[data-testid="block-time-0"]')
    // The gutter has the start: the title line only adds the end as a duration hint.
    expect(wrapper.find('[data-testid="block-gutter-0"]').text()).toBe('11:00')
    expect(time.text()).toBe('→ 12:00')
    expect(time.attributes('title')).toBe('11:00-12:00')
    expect(time.classes()).toContain('font-mono')
    expect(wrapper.find('[data-testid="block-title-0"]').text()).toBe('Plain task')
    expect(wrapper.find('[data-testid="block-reason-0"]').text()).toBe(HOSTILE)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  it('renders the blocks in flow with the duration as min-height, in start order', async () => {
    const { wrapper } = await mountTimeline([
      block({ start: '2026-12-08T11:00:00+01:00', end: '2026-12-08T12:00:00+01:00' }),
    ])

    // No absolute positioning: the block is a flow item with its own gutter time.
    const card = wrapper.find('[data-testid="plan-block-0"]')
    expect(card.attributes('style')).toContain('min-height: 60px')
    expect(card.attributes('style')).toContain('margin-top: 0px')
    expect(card.attributes('style')).not.toMatch(/(^|;\s*)(top|height):/)
    expect(card.classes()).not.toContain('absolute')
    expect(wrapper.find('[data-testid="block-gutter-0"]').text()).toBe('11:00')
  })

  // Mandatory 1: back-to-back 30-minute blocks and a 60-minute block are in flow, with the
  // expected gaps; nothing is absolutely positioned; compact below 45 minutes is kept.
  it('lays back-to-back 30-minute blocks and a 60-minute block out in flow, with the gaps', async () => {
    const { wrapper } = await mountTimeline([
      block({ start: '2026-12-08T13:00:00+01:00', end: '2026-12-08T13:30:00+01:00' }),
      block({ start: '2026-12-08T13:30:00+01:00', end: '2026-12-08T14:30:00+01:00' }),
      block({ start: '2026-12-08T15:00:00+01:00', end: '2026-12-08T15:30:00+01:00' }),
    ])

    const cards = wrapper.findAll('[data-testid^="plan-block-"]')
    expect(cards).toHaveLength(3)
    // In start order, in normal flow: no block is absolutely positioned.
    for (const card of cards) {
      expect(card.classes()).not.toContain('absolute')
      expect(card.attributes('style')).not.toMatch(/(^|;\s*)(top|height):/)
    }
    // Back to back: no gap; then a 30-minute gap after the 60-minute block ends at 14:30.
    expect(cards.map((card) => card.attributes('data-gap'))).toEqual(['0', '0', '30'])
    expect(cards.map((card) => /min-height:\s*(\d+)px/.exec(card.attributes('style') ?? '')?.[1])).toEqual([
      '44',
      '60',
      '44',
    ])
    // Compact below 45 minutes is kept; the 60-minute block is not compact.
    expect(cards.map((card) => card.attributes('data-compact'))).toEqual(['true', 'false', 'true'])
  })

  // Mandatory (R-02b): the compact layout below 45 minutes shows the icon button.
  it('shows the compact layout with the icon button below 45 minutes', async () => {
    const { wrapper } = await mountTimeline([
      block({ taskTitle: 'Standup', start: '2026-12-08T11:00:00+01:00', end: '2026-12-08T11:30:00+01:00' }),
    ])

    const card = wrapper.find('[data-testid="plan-block-0"]')
    expect(card.attributes('data-compact')).toBe('true')
    const button = wrapper.find('[data-testid="block-propose-0"]')
    expect(button.exists()).toBe(true)
    expect(button.attributes('aria-label')).toBe('Add Standup to calendar')
    // The reason is one truncated line, the full text in the title.
    const reason = wrapper.find('[data-testid="block-reason-0"]')
    expect(reason.classes()).toContain('truncate')
    expect(reason.attributes('title')).toBe('The morning is free.')
    // A 60-minute block keeps the regular layout.
    const { wrapper: regular } = await mountTimeline([
      block({ start: '2026-12-08T11:00:00+01:00', end: '2026-12-08T12:00:00+01:00' }),
    ])
    expect(regular.find('[data-testid="plan-block-0"]').attributes('data-compact')).toBe('false')
  })

  // Mandatory (R-02b): the hour labels come from the blocks, not a separate axis.
  it('shows the start time of every block in its own gutter, and nothing without blocks', async () => {
    const { wrapper } = await mountTimeline([
      block({ start: '2026-12-08T09:00:00+01:00', end: '2026-12-08T11:00:00+01:00' }),
      block({ start: '2026-12-08T13:00:00+01:00', end: '2026-12-08T14:00:00+01:00' }),
    ])

    expect(wrapper.findAll('[data-testid^="block-gutter-"]').map((row) => row.text())).toEqual([
      '09:00',
      '13:00',
    ])

    const { wrapper: empty } = await mountTimeline([])
    expect(empty.find('[data-testid="timeline-list"]').exists()).toBe(false)
  })

  // Mandatory (R-02b, B-009): the title links to the task's edit page when the task is known.
  it('links the task title to /tasks/{id}/edit only when the task is known', async () => {
    const { wrapper } = await mountTimeline([
      block({ taskId: 'overdue', taskTitle: 'Overdue task' }),
      block({ taskId: 'unknown-task', taskTitle: 'Unknown task' }),
    ])

    const link = wrapper.find('[data-testid="block-title-0"]')
    expect(link.element.tagName).toBe('A')
    expect(link.attributes('href')).toBe('/tasks/overdue/edit')
    expect(wrapper.find('[data-testid="block-title-1"]').element.tagName).toBe('SPAN')
    expect(wrapper.find('a[href="/tasks/unknown-task/edit"]').exists()).toBe(false)
  })

  // Mandatory (R-02b): hostile text in a title or a reason stays literal.
  it('renders hostile text in a block title and reason literally', async () => {
    const { wrapper } = await mountTimeline([
      block({ taskTitle: HOSTILE, reason: HOSTILE, start: '2026-12-08T11:00:00+01:00', end: '2026-12-08T11:30:00+01:00' }),
    ])

    expect(wrapper.find('[data-testid="block-title-0"]').text()).toBe(HOSTILE)
    expect(wrapper.find('[data-testid="block-reason-0"]').text()).toBe(HOSTILE)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  // Mandatory 4: the button is only for future blocks without a proposal.
  it('offers "Add to calendar" only for a future block without a proposal', async () => {
    const { wrapper } = await mountTimeline([
      block({ start: '2026-12-08T11:00:00+01:00', end: '2026-12-08T12:00:00+01:00' }),
      block({ start: '2026-12-08T08:00:00+01:00', end: '2026-12-08T09:00:00+01:00' }),
      block({ proposalId: PROPOSAL_ID, proposalStatus: 'proposed' }),
    ])

    expect(wrapper.find('[data-testid="block-propose-0"]').text()).toBe('Add to calendar')
    // Already started (now is 10:00).
    expect(wrapper.find('[data-testid="block-propose-1"]').exists()).toBe(false)
    // Already proposed.
    expect(wrapper.find('[data-testid="block-propose-2"]').exists()).toBe(false)
  })

  // Mandatory 4: 201 shows "Proposed", the link with the id and marks proposals stale.
  it('shows "Proposed" and the link after a 201 and marks proposals stale', async () => {
    vi.mocked(createBlockProposal).mockResolvedValue({
      id: PROPOSAL_ID,
      status: 'proposed',
    } as Awaited<ReturnType<typeof createBlockProposal>>)
    const { wrapper } = await mountTimeline([block()])

    await wrapper.find('[data-testid="block-propose-0"]').trigger('click')
    await flushPromises()

    expect(createBlockProposal).toHaveBeenCalledWith(PLAN_ID, 0)
    expect(wrapper.find('[data-testid="block-proposal-status-0"]').text()).toBe('Proposed')
    const link = wrapper.find('[data-testid="block-proposal-link-0"]')
    expect(link.attributes('href')).toBe(`/calendar/proposals/${PROPOSAL_ID}`)
    expect(wrapper.find('[data-testid="block-propose-0"]').exists()).toBe(false)
    expect(useSyncStore().isStale('proposals')).toBe(true)
  })

  // Mandatory 4: a 409 already proposed uses the returned id.
  it('uses the proposal id of a 409 block_already_proposed', async () => {
    vi.mocked(createBlockProposal).mockRejectedValue(
      new BlockAlreadyProposedError(
        new ApiError('The plan block already has a proposal.', {
          status: 409,
          extensions: { proposalId: PROPOSAL_ID },
        }),
      ),
    )
    const { wrapper } = await mountTimeline([block()])

    await wrapper.find('[data-testid="block-propose-0"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="block-proposal-status-0"]').text()).toBe('Proposed')
    expect(wrapper.find('[data-testid="block-proposal-link-0"]').attributes('href')).toBe(
      `/calendar/proposals/${PROPOSAL_ID}`,
    )
  })

  // Mandatory 4: the superseded message.
  it('says a newer plan replaced this one on a 409 plan_superseded', async () => {
    vi.mocked(createBlockProposal).mockRejectedValue(
      new PlanSupersededError(new ApiError('The daily plan is superseded.', { status: 409 })),
    )
    const { wrapper } = await mountTimeline([block()])

    await wrapper.find('[data-testid="block-propose-0"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="block-proposal-error-0"]').text()).toBe(
      'A newer plan replaced this one.',
    )
    expect(wrapper.find('[data-testid="block-proposal-status-0"]').exists()).toBe(false)
  })

  // Mandatory 4: a 400 shows the field error text.
  it('shows the field error text of a 400', async () => {
    vi.mocked(createBlockProposal).mockRejectedValue(
      new ApiError('The request was rejected.', {
        status: 400,
        errors: { start: ['The block has already started.'] },
      }),
    )
    const { wrapper } = await mountTimeline([block()])

    await wrapper.find('[data-testid="block-propose-0"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="block-proposal-error-0"]').text()).toBe(
      'start: The block has already started.',
    )
  })

  // Mandatory 4: a created proposal says so; nothing else claims the calendar has the event.
  it('shows "Added to calendar" for a created proposal and no button', async () => {
    const { wrapper } = await mountTimeline([
      block({ proposalId: PROPOSAL_ID, proposalStatus: 'created' }),
    ])

    expect(wrapper.find('[data-testid="block-proposal-status-0"]').text()).toBe('Added to calendar')
    expect(wrapper.find('[data-testid="block-propose-0"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="block-proposal-link-0"]').exists()).toBe(true)
  })

  it.each([
    ['proposed', 'Proposed'],
    ['approving', 'Approving'],
    ['rejected', 'Rejected'],
    ['failed', 'Failed'],
  ] as const)('never claims the calendar for a %s proposal', async (status, label) => {
    const { wrapper } = await mountTimeline([
      block({ proposalId: PROPOSAL_ID, proposalStatus: status }),
    ])

    const text = wrapper.find('[data-testid="plan-block-0"]').text()
    expect(text).toContain(label)
    expect(text.toLowerCase()).not.toContain('in your calendar')
    expect(text).not.toContain('Added to calendar')
  })
})
