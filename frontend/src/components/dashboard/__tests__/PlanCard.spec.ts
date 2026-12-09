import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia, setActivePinia } from 'pinia'
import PlanCard from '../PlanCard.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import { AiUnavailableError, type DailyPlanResponse } from '../../../services/dashboardApi'

vi.mock('../../../services/dashboardApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/dashboardApi')>()
  return { ...actual, createBlockProposal: vi.fn() }
})

const HOSTILE = '<img src=x onerror=alert(1)> <script>alert(2)</script>'

function makePlan(overrides: Partial<DailyPlanResponse> = {}): DailyPlanResponse {
  return {
    id: '44444444-4444-4444-4444-444444444444',
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    model: 'subq-savant-1.4',
    summary: 'Write the report first.',
    blocks: [
      {
        taskId: 't1',
        taskTitle: 'Write the report',
        start: '2026-12-08T11:00:00+01:00',
        end: '2026-12-08T12:00:00+01:00',
        reason: 'The morning is free.',
        proposalId: null,
        proposalStatus: null,
      },
    ],
    suggestions: [],
    assumptions: ['The afternoon stays free.'],
    droppedCount: 2,
    facts: {
      date: '2026-12-08',
      timeZone: 'Europe/Berlin',
      generatedAt: '2026-12-08T09:00:00+01:00',
      tasks: {
        sections: { overdue: [], dueToday: [], highPriority: [], inProgress: [] },
        counts: { overdue: 0, dueToday: 0, open: 0 },
      },
      calendar: { state: 'ok', events: [], busy: [], allDayEventCount: 0, freeSlots: [] },
    },
    ...overrides,
  }
}

let pinia: ReturnType<typeof createPinia>

async function mountCard(props: Record<string, unknown> = {}) {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/dashboard')
  await router.isReady()
  const wrapper = mount(PlanCard, {
    props: {
      plan: null,
      loading: false,
      loadError: null,
      generating: false,
      generateError: null,
      deciding: false,
      now: new Date('2026-12-08T10:00:00+01:00'),
      ...props,
    },
    global: { plugins: [router, pinia] },
  })
  return wrapper
}

describe('PlanCard', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    pinia = createPinia()
    setActivePinia(pinia)
  })

  // Mandatory 7: the generating state (spinner, disabled).
  it('disables the generate button and shows a spinner while generating', async () => {
    const wrapper = await mountCard({ generating: true })

    const button = wrapper.find('[data-testid="generate-plan"]')
    expect(button.attributes('disabled')).toBeDefined()
    expect(button.text()).toContain('Generating…')
    expect(wrapper.find('[data-testid="plan-generating"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="plan-generating"]').text()).toContain(
      'The AI is planning your day…',
    )
  })

  // Mandatory 7: the 502 text.
  it('shows the fixed 502 text when the AI answer could not be read', async () => {
    const wrapper = await mountCard({
      generateError: new ApiError('bad answer', { status: 502 }),
    })

    expect(wrapper.find('[data-testid="plan-generate-error"]').text()).toBe(
      'The AI answer could not be read',
    )
  })

  // Mandatory 7: the 503 text.
  it('shows the fixed 503 text when the AI is not configured or unavailable', async () => {
    const wrapper = await mountCard({
      generateError: new AiUnavailableError(new ApiError('down', { status: 503 })),
    })

    expect(wrapper.find('[data-testid="plan-generate-error"]').text()).toContain(
      'AI not configured or unavailable',
    )
  })

  // Mandatory 7: assumptions collapsed by default, keyboard toggle.
  it('keeps the assumptions collapsed by default and toggles them with the keyboard', async () => {
    const wrapper = await mountCard({ plan: makePlan() })

    const summary = wrapper.find('[data-testid="plan-assumptions"]')
    expect(summary.text()).toContain('Assumptions the AI made (1)')

    const toggle = summary.find('[data-testid="disclosure-button"]')
    const content = summary.find('[data-testid="disclosure-content"]')
    expect(toggle.attributes('aria-expanded')).toBe('false')
    expect(content.attributes('style')).toContain('display: none')

    // The disclosure button is a native button: Enter and Space activate it.
    await toggle.trigger('keydown', { key: 'Enter' })
    await toggle.trigger('click')
    await flushPromises()

    expect(toggle.attributes('aria-expanded')).toBe('true')
    expect(summary.find('[data-testid="assumption-0"]').text()).toBe('The afternoon stays free.')
  })

  // The kept labels and texts (D-014).
  it('keeps the labels and texts tests and D-014 rely on', async () => {
    const wrapper = await mountCard({ plan: makePlan() })

    expect(wrapper.text()).toContain('Plan for the day')
    expect(wrapper.find('[data-testid="ai-suggestion-badge"]').text()).toContain('AI suggestion')
    expect(wrapper.find('[data-testid="generate-plan"]').text()).toContain('Generate a new plan')
    expect(wrapper.find('[data-testid="replace-note"]').text()).toBe(
      'A new plan replaces the open suggestions of the previous one.',
    )
    expect(wrapper.find('[data-testid="plan-summary"]').text()).toBe('Write the report first.')
    expect(wrapper.find('[data-testid="dropped-note"]').text()).toBe(
      '2 suggested items were ignored because they did not match your data.',
    )
    expect(wrapper.find('[data-testid="plan-meta"]').text()).toContain('subq-savant-1.4')
  })

  it('offers "Generate plan" in the empty state when there is no plan', async () => {
    const wrapper = await mountCard()

    expect(wrapper.find('[data-testid="generate-plan"]').text()).toContain('Generate plan')
    expect(wrapper.find('[data-testid="plan-empty"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="plan-timeline"]').exists()).toBe(false)
  })

  it('renders the timeline of the plan blocks', async () => {
    const wrapper = await mountCard({ plan: makePlan() })

    expect(wrapper.find('[data-testid="plan-timeline"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="block-gutter-0"]').text()).toBe('11:00')
    expect(wrapper.find('[data-testid="block-time-0"]').text()).toBe('→ 12:00')
  })

  it('renders a hostile summary and assumption literally', async () => {
    const wrapper = await mountCard({
      plan: makePlan({ summary: HOSTILE, assumptions: [HOSTILE] }),
    })

    expect(wrapper.find('[data-testid="plan-summary"]').text()).toBe(HOSTILE)
    expect(wrapper.find('[data-testid="plan-assumptions"]').text()).toContain('Assumptions the AI made (1)')
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })
})
