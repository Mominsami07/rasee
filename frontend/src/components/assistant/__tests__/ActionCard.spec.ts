import { describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import ActionCard from '../ActionCard.vue'
import { createAppRouter } from '../../../router'
import type { AssistantAction } from '../../../services/assistantApi'
import { getTask, type Task } from '../../../services/tasksApi'
import { actionBadge, calendarProposalId } from '../../../assistant/actionView'
import { useCategoriesStore } from '../../../stores/categories'

vi.mock('../../../services/tasksApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/tasksApi')>()
  return { ...actual, getTask: vi.fn() }
})

vi.mock('../../../services/categoriesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/categoriesApi')>()
  return { ...actual, listCategories: vi.fn().mockResolvedValue([]) }
})

const proposalId = '33333333-3333-3333-3333-333333333333'

/**
 * One recorded action. `result` is the stored JSON of `ToolJson.SerializeResult`:
 * `{ status, actionId, data?, errors?, message }`.
 */
function makeAction(overrides: Partial<AssistantAction> = {}): AssistantAction {
  return {
    id: '22222222-2222-2222-2222-222222222222',
    conversationId: '11111111-1111-1111-1111-111111111111',
    messageId: '44444444-4444-4444-4444-444444444444',
    toolCallId: 'call_a',
    toolName: 'propose_calendar_event',
    arguments: { summary: 'Planning', description: null, location: null, start: '2026-03-25T10:00:00+01:00', end: '2026-03-25T11:00:00+01:00' },
    risk: 'write',
    status: 'executed',
    result: {
      status: 'succeeded',
      actionId: '22222222-2222-2222-2222-222222222222',
      data: {
        proposalId,
        status: 'proposed',
        start: '2026-03-25T10:00:00.0000000+01:00',
        end: '2026-03-25T11:00:00.0000000+01:00',
        conflictCount: 0,
        conflictCheck: 'checked',
      },
      message:
        'Event proposal saved. Nothing was added to Google Calendar yet: the user must review and approve it on the calendar page.',
    },
    errors: null,
    description: null,
    createdAtUtc: '2026-12-08T10:00:00Z',
    decidedAtUtc: null,
    ...overrides,
  }
}

async function mountCard(action: AssistantAction) {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/assistant')
  await router.isReady()
  const pinia = createPinia()

  const wrapper = mount(ActionCard, {
    props: { action },
    global: { plugins: [router, pinia] },
  })
  await flushPromises()
  return { wrapper, router, pinia }
}

function makeTask(overrides: Partial<Task> = {}): Task {
  return {
    id: 'aaaaaaaa-0000-0000-0000-000000000001',
    title: 'Buy milk',
    description: null,
    status: 'todo',
    priority: 'medium',
    dueDate: null,
    categoryId: null,
    categoryName: null,
    createdAtUtc: '',
    updatedAtUtc: '',
    completedAtUtc: null,
    isOverdue: false,
    ...overrides,
  }
}

describe('ActionCard for a calendar proposal', () => {
  it('shows "Proposal saved" and a link to the proposal for an executed propose_calendar_event', async () => {
    const { wrapper, router } = await mountCard(makeAction())

    expect(wrapper.find('[data-testid="action-badge"]').text()).toBe('Proposal saved')
    expect(wrapper.find('[data-testid="action-badge"]').text()).not.toBe('Done')

    const link = wrapper.find('[data-testid="action-review-in-calendar"]')
    expect(link.exists()).toBe(true)
    expect(link.text()).toBe('Review in Calendar')
    expect(link.attributes('href')).toBe(`/calendar/proposals/${proposalId}`)
    expect(router.resolve(`/calendar/proposals/${proposalId}`).name).toBe('calendar-proposal')
  })

  it('shows no link when the proposal id is missing', async () => {
    const action = makeAction()
    ;(action.result as { data?: unknown }).data = { status: 'proposed', conflictCount: 0 }
    const { wrapper } = await mountCard(action)

    expect(wrapper.find('[data-testid="action-review-in-calendar"]').exists()).toBe(false)
  })

  it('shows no link when the proposal id is not a Guid', async () => {
    const action = makeAction()
    ;(action.result as { data?: unknown }).data = { proposalId: 'not-a-guid', status: 'proposed' }
    const { wrapper } = await mountCard(action)

    expect(wrapper.find('[data-testid="action-review-in-calendar"]').exists()).toBe(false)
  })

  it('keeps the normal card for a get_busy_times action', async () => {
    const { wrapper } = await mountCard(
      makeAction({
        toolName: 'get_busy_times',
        risk: 'read',
        result: {
          status: 'succeeded',
          actionId: 'x',
          data: { timeZone: 'Europe/Berlin', from: '2026-03-24', to: '2026-03-24', busy: [] },
          message: 'No busy time in that range.',
        },
      }),
    )

    expect(wrapper.find('[data-testid="action-badge"]').text()).toBe('Done')
    expect(wrapper.find('[data-testid="action-review-in-calendar"]').exists()).toBe(false)
  })
})

describe('ActionCard for a remember call', () => {
  const rememberAction = (overrides: Partial<AssistantAction> = {}) =>
    makeAction({
      toolName: 'remember',
      risk: 'requiresApproval',
      status: 'pendingApproval',
      arguments: { category: 'preference', text: 'I prefer deep work before noon' },
      result: {
        status: 'pending_approval',
        actionId: '22222222-2222-2222-2222-222222222222',
        data: { category: 'preference', text: 'I prefer deep work before noon' },
        message: 'Save to memory: "I prefer deep work before noon" (preference)',
      },
      ...overrides,
    })

  it('shows "Save to memory", the category in words and the exact text in a quote', async () => {
    const { wrapper } = await mountCard(rememberAction())

    const card = wrapper.find('[data-testid="remember-card"]')
    expect(card.exists()).toBe(true)
    expect(card.text()).toContain('Save to memory')
    expect(wrapper.find('[data-testid="remember-category"]').text()).toBe('Category: Preference')
    expect(wrapper.find('blockquote[data-testid="remember-text"]').text()).toBe(
      'I prefer deep work before noon',
    )
    // Not the raw argument table.
    expect(wrapper.find('dl').exists()).toBe(false)
    expect(wrapper.find('[data-testid="action-summary"]').exists()).toBe(false)
  })

  it('keeps the approval buttons of a pending remember', async () => {
    const { wrapper } = await mountCard(rememberAction())

    // R-05: the visible label is short; the accessible name still says what is approved.
    expect(wrapper.find('[data-testid="action-approve"]').text()).toBe('Approve')
    expect(wrapper.find('[data-testid="action-approve"]').attributes('aria-label')).toBe(
      'Approve remember',
    )
    expect(wrapper.find('[data-testid="action-reject"]').text()).toBe('Reject')
    expect(wrapper.find('[data-testid="action-reject"]').attributes('aria-label')).toBe(
      'Reject remember',
    )
  })

  it('stays honest after approval: the badge comes from the server status', async () => {
    const { wrapper } = await mountCard(
      rememberAction({
        status: 'approvedExecuted',
        result: { status: 'succeeded', actionId: 'x', message: 'Saved to memory.' },
      }),
    )

    expect(wrapper.find('[data-testid="action-badge"]').text()).toBe('Approved and done')
    expect(wrapper.find('[data-testid="action-result"]').text()).toBe('Saved to memory.')
    expect(wrapper.find('[data-testid="remember-text"]').text()).toBe('I prefer deep work before noon')
  })

  it('never says done while the approval is pending', async () => {
    const { wrapper } = await mountCard(rememberAction())

    expect(wrapper.find('[data-testid="action-badge"]').text()).toBe('Waiting for your approval')
    expect(wrapper.find('[data-testid="action-result"]').exists()).toBe(false)
  })

  it('keeps the normal card for another tool', async () => {
    const { wrapper } = await mountCard(
      makeAction({
        toolName: 'delete_task',
        status: 'pendingApproval',
        arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001' },
        result: { status: 'pending_approval', actionId: 'x', message: 'Delete it?' },
      }),
    )

    expect(wrapper.find('[data-testid="remember-card"]').exists()).toBe(false)
    expect(wrapper.find('dl').text()).toContain('aaaaaaaa-0000-0000-0000-000000000001')
  })
})

describe('calendarProposalId / actionBadge', () => {
  it('reads the id only from an executed proposal tool', () => {
    expect(calendarProposalId(makeAction())).toBe(proposalId)
    expect(calendarProposalId(makeAction({ toolName: 'create_task' }))).toBeNull()
    expect(calendarProposalId(makeAction({ status: 'failed' }))).toBeNull()
    expect(actionBadge(makeAction({ status: 'failed' }))).toEqual({ label: 'Failed', tone: 'failure' })
  })
})

describe('ActionCard: ToolCard', () => {
  it('shows a success-soft card with the Done pill, the tool, the argument and the result', async () => {
    const { wrapper } = await mountCard(
      makeAction({
        toolName: 'list_tasks',
        status: 'executed',
        arguments: { overdue: true },
        result: { status: 'succeeded', actionId: 'x', message: '3 tasks found.' },
      }),
    )

    expect(wrapper.attributes('data-status')).toBe('executed')
    expect(wrapper.classes()).toContain('bg-success-soft')
    expect(wrapper.find('[data-testid="action-badge"]').text()).toBe('Done')
    expect(wrapper.find('[data-testid="action-tool"]').text()).toBe('list_tasks')
    expect(wrapper.find('[data-testid="action-tool"]').classes()).toContain('font-mono')
    expect(wrapper.find('[data-testid="action-summary"]').text()).toBe('overdue: true')
    expect(wrapper.find('[data-testid="action-result"]').text()).toBe('3 tasks found.')
  })

  it('shows a danger-soft card with the error of a failed call', async () => {
    const { wrapper } = await mountCard(
      makeAction({
        toolName: 'create_task',
        status: 'failed',
        arguments: { title: '' },
        result: { status: 'failed', actionId: 'x', message: 'The arguments are invalid.' },
        errors: { title: ['Title is required.'] },
      }),
    )

    expect(wrapper.classes()).toContain('bg-danger-soft')
    expect(wrapper.find('[data-testid="action-badge"]').text()).toBe('Failed')
    expect(wrapper.find('[data-testid="action-tool"]').text()).toBe('create_task')
    expect(wrapper.find('[data-testid="action-errors"]').text()).toContain('Title is required.')
  })

  it('renders hostile argument and result text literally', async () => {
    const hostile = '<img src=x onerror=alert(1)>'
    const { wrapper } = await mountCard(
      makeAction({
        toolName: 'create_task',
        status: 'executed',
        arguments: { title: hostile },
        result: { status: 'succeeded', actionId: 'x', message: hostile },
      }),
    )

    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('[data-testid="action-summary"]').text()).toBe(hostile)
    expect(wrapper.find('[data-testid="action-result"]').text()).toBe(hostile)
  })
})

describe('ActionCard: the approval diff', () => {
  const updateAction = (overrides: Partial<AssistantAction> = {}) =>
    makeAction({
      toolName: 'update_task',
      risk: 'requiresApproval',
      status: 'pendingApproval',
      arguments: {
        id: 'aaaaaaaa-0000-0000-0000-000000000001',
        title: 'Buy milk',
        priority: 'high',
        dueDate: '2026-12-10',
      },
      result: { status: 'pending_approval', actionId: 'x', message: 'Update it?' },
      ...overrides,
    })

  it('lists only the changed fields, the old value struck through, the new one in warning', async () => {
    vi.mocked(getTask).mockResolvedValue(makeTask({ dueDate: '2026-12-10' }))
    const { wrapper } = await mountCard(updateAction())

    expect(getTask).toHaveBeenCalledTimes(1)
    const rows = wrapper.findAll('[data-testid="diff-row"]')
    expect(rows.map((row) => row.attributes('data-field'))).toEqual(['priority'])

    const row = rows[0]
    expect(row.find('th').text()).toBe('priority')
    expect(row.find('[data-testid="diff-old"]').text()).toBe('medium')
    expect(row.find('[data-testid="diff-old"]').classes()).toContain('text-muted')
    expect(row.find('[data-testid="diff-old"]').classes()).toContain('line-through')
    expect(row.find('[data-testid="diff-new"]').text()).toBe('high')
    expect(row.find('[data-testid="diff-new"]').classes()).toContain('text-warning')
    expect(wrapper.find('[data-testid="diff-unavailable"]').exists()).toBe(false)
  })

  it('shows the new values while loading, then the diff', async () => {
    let resolveTask: (task: Task) => void = () => {}
    vi.mocked(getTask).mockImplementation(() => new Promise((resolve) => (resolveTask = resolve)))
    const { wrapper } = await mountCard(updateAction())

    expect(wrapper.find('[data-testid="diff-loading"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="diff-old"]').exists()).toBe(false)
    expect(wrapper.findAll('[data-testid="diff-new"]').map((cell) => cell.text())).toEqual([
      'Buy milk',
      'high',
      '2026-12-10',
    ])

    resolveTask(makeTask())
    await flushPromises()
    expect(wrapper.find('[data-testid="diff-loading"]').exists()).toBe(false)
    // priority and dueDate change; the title does not.
    expect(wrapper.findAll('[data-testid="diff-row"]').map((row) => row.attributes('data-field'))).toEqual([
      'priority',
      'dueDate',
    ])
  })

  it('shows the new values with a note when the fetch fails', async () => {
    vi.mocked(getTask).mockRejectedValue(new Error('Not found.'))
    const { wrapper } = await mountCard(updateAction())

    expect(wrapper.find('[data-testid="diff-old"]').exists()).toBe(false)
    expect(wrapper.findAll('[data-testid="diff-new"]').map((cell) => cell.text())).toEqual([
      'Buy milk',
      'high',
      '2026-12-10',
    ])
    expect(wrapper.find('[data-testid="diff-unavailable"]').text()).toBe('Current values unavailable')
  })

  it('fetches the current task once per card, not once per render', async () => {
    vi.mocked(getTask).mockResolvedValue(makeTask())
    const { wrapper } = await mountCard(updateAction())

    await wrapper.setProps({ busy: true })
    await wrapper.setProps({ busy: false })
    await flushPromises()

    expect(getTask).toHaveBeenCalledTimes(1)
  })

  // Mandatory 4: the label is "category" with the name from the categories store.
  it('shows a category change as "category" with the names from the store', async () => {
    vi.mocked(getTask).mockResolvedValue(makeTask({ categoryId: 'cat-1' }))
    const { wrapper, pinia } = await mountCard(
      updateAction({ arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001', categoryId: 'cat-2' } }),
    )

    const store = useCategoriesStore(pinia)
    store.items = [
      { id: 'cat-1', name: 'Work', color: null, createdAtUtc: '' },
      { id: 'cat-2', name: 'Personal', color: null, createdAtUtc: '' },
    ]
    await flushPromises()

    const rows = wrapper.findAll('[data-testid="diff-row"]')
    expect(rows.map((row) => row.attributes('data-field'))).toEqual(['category'])
    expect(rows[0].find('th').text()).toBe('category')
    expect(rows[0].find('[data-testid="diff-old"]').text()).toBe('Work')
    expect(rows[0].find('[data-testid="diff-new"]').text()).toBe('Personal')
  })

  // Mandatory 4: null, undefined, "" and whitespace-only are one empty value, never a change.
  it('lists no row for a field that stays empty (null vs "" vs undefined)', async () => {
    vi.mocked(getTask).mockResolvedValue(makeTask({ categoryId: null, description: null }))
    const { wrapper } = await mountCard(
      updateAction({ arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001', categoryId: '', description: '   ' } }),
    )

    expect(wrapper.find('[data-testid="approval-diff"]').exists()).toBe(false)
    expect(wrapper.findAll('[data-testid="diff-row"]')).toHaveLength(0)
  })

  it('keeps the plain argument table for a pending tool that is not a task update', async () => {
    vi.mocked(getTask).mockResolvedValue(makeTask())
    const { wrapper } = await mountCard(
      makeAction({
        toolName: 'delete_task',
        status: 'pendingApproval',
        arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001' },
      }),
    )

    expect(getTask).not.toHaveBeenCalled()
    expect(wrapper.find('[data-testid="approval-diff"]').exists()).toBe(false)
    expect(wrapper.find('dl').text()).toContain('aaaaaaaa-0000-0000-0000-000000000001')
  })

  it('says Applied only after a server-approved action, and shows the error code otherwise', async () => {
    vi.mocked(getTask).mockResolvedValue(makeTask())
    const { wrapper } = await mountCard(updateAction())

    expect(wrapper.find('[data-testid="action-applied"]').exists()).toBe(false)

    await wrapper.setProps({
      decisionErrorCode: 'tool_execution_failed',
      decisionErrors: ['The server failed to handle the request.'],
    })
    expect(wrapper.find('[data-testid="action-applied"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="action-not-applied"]').text()).toBe(
      'Not applied: tool_execution_failed',
    )

    await wrapper.setProps({
      action: updateAction({ status: 'approvedExecuted' }),
      decisionErrorCode: null,
      decisionErrors: [],
    })
    expect(wrapper.find('[data-testid="action-applied"]').text()).toBe('Applied')
  })
})
