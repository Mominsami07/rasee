import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import ApprovalPanel from '../ApprovalPanel.vue'
import SuggestionCard from '../SuggestionCard.vue'
import { createAppRouter } from '../../../router'
import type { PlanSuggestionResponse } from '../../../services/dashboardApi'
import type { SuggestionOutcome } from '../../../stores/dashboard'

const SUGGESTION_ID = '55555555-5555-5555-5555-555555555551'
const TASK_ID = '11111111-1111-1111-1111-111111111111'

const HOSTILE = '<img src=x onerror=alert(1)> <script>alert(2)</script>'

function suggestion(overrides: Partial<PlanSuggestionResponse> = {}): PlanSuggestionResponse {
  return {
    id: SUGGESTION_ID,
    kind: 'setPriority',
    taskId: TASK_ID,
    taskTitle: 'Write the report',
    value: 'High',
    reason: 'It is overdue.',
    status: 'proposed',
    ...overrides,
  }
}

async function testRouter() {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/dashboard')
  await router.isReady()
  return router
}

async function mountPanel(outcomes: Record<string, SuggestionOutcome> = {}, items = [suggestion()]) {
  const router = await testRouter()
  return mount(ApprovalPanel, {
    props: { suggestions: items, outcomes, deciding: false },
    global: { plugins: [router] },
  })
}

async function mountCard(
  item: PlanSuggestionResponse,
  outcome: SuggestionOutcome | undefined = undefined,
) {
  const router = await testRouter()
  return mount(SuggestionCard, {
    props: { suggestion: item, outcome },
    global: { plugins: [router] },
  })
}

describe('ApprovalPanel and SuggestionCard', () => {
  // Mandatory 5: the kind line, the title, the reason, Approve/Reject.
  it('shows the kind line, the task, the reason and the two buttons', async () => {
    const wrapper = await mountPanel()

    expect(wrapper.find('[data-testid="approval-heading"]').text()).toBe('Needs your approval')
    expect(wrapper.find('[data-testid="approval-count"]').text()).toBe('1')
    expect(wrapper.find('[data-testid="approval-count-line"]').text()).toBe('1 change awaits approval')
    expect(wrapper.find(`[data-testid="suggestion-kind-${SUGGESTION_ID}"]`).text()).toBe(
      'Set priority → High',
    )
    expect(wrapper.find(`[data-testid="suggestion-task-${SUGGESTION_ID}"]`).text()).toBe(
      'Write the report',
    )
    expect(wrapper.find(`[data-testid="suggestion-reason-${SUGGESTION_ID}"]`).text()).toBe(
      'It is overdue.',
    )
    expect(wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_ID}"]`).exists()).toBe(true)
    expect(wrapper.find(`[data-testid="suggestion-reject-${SUGGESTION_ID}"]`).exists()).toBe(true)
  })

  // Mandatory 5: nothing is applied before the response.
  it('shows nothing applied while the decision is in flight', async () => {
    const wrapper = await mountPanel({
      [SUGGESTION_ID]: { response: null, error: null, busy: true },
    })

    expect(wrapper.find('[data-testid^="suggestion-applied"]').exists()).toBe(false)
    expect(wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_ID}"]`).attributes('disabled')).toBeDefined()
    expect(wrapper.find(`[data-testid="suggestion-reject-${SUGGESTION_ID}"]`).attributes('disabled')).toBeDefined()
  })

  // Mandatory 5: approve -> applied banner from the server response.
  it('shows the applied banner from the server response', async () => {
    const wrapper = await mountPanel({
      [SUGGESTION_ID]: {
        response: {
          id: SUGGESTION_ID,
          status: 'applied',
          errorCode: null,
          message: 'Change applied to the task.',
        },
        error: null,
        busy: false,
      },
    })

    expect(wrapper.find(`[data-testid="suggestion-applied-${SUGGESTION_ID}"]`).text()).toBe(
      '✓ Applied: Change applied to the task.',
    )
    expect(wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_ID}"]`).exists()).toBe(false)
  })

  // Mandatory 5: not applied shows the code.
  it('shows "Not applied" with the error code of a failed approve', async () => {
    const wrapper = await mountPanel({
      [SUGGESTION_ID]: {
        response: {
          id: SUGGESTION_ID,
          status: 'failed',
          errorCode: 'task_not_found',
          message: 'The change was not applied to the task.',
        },
        error: null,
        busy: false,
      },
    })

    expect(wrapper.find(`[data-testid="suggestion-not-applied-${SUGGESTION_ID}"]`).text()).toBe(
      'Not applied: task_not_found',
    )
    expect(wrapper.find('[data-testid^="suggestion-applied"]').exists()).toBe(false)
  })

  // Mandatory 5: reject.
  it('collapses a reject into the muted banner', async () => {
    const wrapper = await mountPanel({
      [SUGGESTION_ID]: {
        response: {
          id: SUGGESTION_ID,
          status: 'rejected',
          errorCode: null,
          message: 'The suggestion was rejected. Nothing changed in your tasks.',
        },
        error: null,
        busy: false,
      },
    })

    expect(wrapper.find(`[data-testid="suggestion-rejected-${SUGGESTION_ID}"]`).text()).toBe('Rejected')
  })

  it('emits approve and reject with the suggestion id', async () => {
    const wrapper = await mountPanel()

    await wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_ID}"]`).trigger('click')
    await wrapper.find(`[data-testid="suggestion-reject-${SUGGESTION_ID}"]`).trigger('click')

    expect(wrapper.emitted('approve')).toEqual([[SUGGESTION_ID]])
    expect(wrapper.emitted('reject')).toEqual([[SUGGESTION_ID]])
  })

  it('says nothing needs approval when there is no suggestion', async () => {
    const wrapper = await mountPanel({}, [])

    expect(wrapper.find('[data-testid="approval-empty"]').text()).toBe('Nothing needs your approval.')
    expect(wrapper.find('[data-testid="approval-count-line"]').text()).toBe('0 changes await approval')
  })

  // Mandatory (R-02b): a suggestion loaded as decided is a one-line banner, not a card, and
  // it is not counted.
  it.each([
    ['applied', 'suggestion-applied', '✓ Applied: Set priority → High · Write the report'],
    ['failed', 'suggestion-not-applied', 'Not applied: failed'],
    ['rejected', 'suggestion-rejected', 'Rejected'],
    ['superseded', 'suggestion-superseded', 'Superseded by a newer plan'],
  ] as const)('renders a %s suggestion loaded from the server as its banner', async (status, testId, text) => {
    const wrapper = await mountPanel({}, [suggestion({ status })])

    const banner = wrapper.find(`[data-testid="${testId}-${SUGGESTION_ID}"]`)
    expect(banner.exists()).toBe(true)
    expect(banner.text()).toBe(text)

    // Not a card: no Status line, no kind line block, no buttons.
    expect(wrapper.find(`[data-testid="suggestion-${SUGGESTION_ID}"]`).exists()).toBe(false)
    expect(wrapper.find(`[data-testid="suggestion-status-${SUGGESTION_ID}"]`).exists()).toBe(false)
    expect(wrapper.text()).not.toContain('Status:')
    expect(wrapper.find(`[data-testid="suggestion-approve-${SUGGESTION_ID}"]`).exists()).toBe(false)

    // The count and the card list only show open suggestions; the decided one is listed.
    expect(wrapper.find('[data-testid="approval-count"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="approval-count-line"]').text()).toBe('0 changes await approval')
    expect(wrapper.find('[data-testid="approval-empty"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="approval-decided"]').text()).toContain('Decided today')
  })

  it('counts only the open suggestions and lists the decided ones apart', async () => {
    const openId = '55555555-5555-5555-5555-555555555552'
    const wrapper = await mountPanel({}, [
      suggestion(),
      suggestion({ id: openId, taskTitle: 'Open task' }),
      suggestion({ id: 'decided', status: 'applied', taskTitle: 'Decided task' }),
    ])

    expect(wrapper.find('[data-testid="approval-count"]').text()).toBe('2')
    expect(wrapper.find('[data-testid="approval-count-line"]').text()).toBe('2 changes await approval')
    const open = wrapper.find('[data-testid="approval-open-list"]')
    expect(open.text()).not.toContain('Decided task')
    expect(wrapper.find('[data-testid="approval-decided-list"]').text()).toContain('Decided task')
  })

  // Mandatory (R-02b, B-009): the task title links to its edit page; no link without a task.
  it('links the task title to /tasks/{id}/edit, and no link when the task is unknown', async () => {
    const wrapper = await mountPanel()

    const title = wrapper.find(`[data-testid="suggestion-task-${SUGGESTION_ID}"]`)
    expect(title.element.tagName).toBe('A')
    expect(title.attributes('href')).toBe(`/tasks/${TASK_ID}/edit`)

    const unknown = await mountCard(suggestion({ taskId: '' }))
    expect(unknown.find(`[data-testid="suggestion-task-${SUGGESTION_ID}"]`).element.tagName).toBe('P')
    expect(unknown.find('a').exists()).toBe(false)
  })

  it('renders a hostile task title and reason literally', async () => {
    const wrapper = await mountCard(suggestion({ taskTitle: HOSTILE, reason: HOSTILE }))

    expect(wrapper.text()).toContain(HOSTILE)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  it('words every suggestion kind', async () => {
    const cases: [PlanSuggestionResponse['kind'], string, string][] = [
      ['setDueDate', '2026-12-10', 'Set due date → 2026-12-10'],
      ['setStatus', 'InProgress', 'Start the task → In progress'],
      ['setStatus', 'Done', 'Set status → Done'],
    ]

    for (const [kind, value, expected] of cases) {
      const wrapper = await mountCard(suggestion({ kind, value }))
      expect(wrapper.find(`[data-testid="suggestion-kind-${SUGGESTION_ID}"]`).text()).toBe(expected)
    }
  })
})
