import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createAppRouter } from '../../../router'
import TaskRow from '../TaskRow.vue'
import { todayLocalIsoDate, type Task } from '../../../services/tasksApi'
import { resetToasts, useToast } from '../../../ui/useToast'

const TASK_ID = '11111111-1111-1111-1111-111111111111'

function makeTask(overrides: Partial<Task> = {}): Task {
  return {
    id: TASK_ID,
    title: 'Write the report',
    description: 'The quarterly numbers',
    status: 'todo',
    priority: 'medium',
    dueDate: null,
    categoryId: null,
    categoryName: null,
    createdAtUtc: '2026-12-01T10:00:00Z',
    updatedAtUtc: '2026-12-01T10:00:00Z',
    completedAtUtc: null,
    isOverdue: false,
    ...overrides,
  }
}

async function mountRow(task: Task = makeTask(), props: Record<string, unknown> = {}) {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/tasks')
  await router.isReady()

  const wrapper = mount(TaskRow, {
    props: { task, ...props },
    global: { plugins: [router] },
  })
  return { wrapper, router }
}

describe('TaskRow', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    resetToasts()
  })

  // Mandatory 2: the complete toggle on a todo task asks for done.
  it('sends done from the complete toggle of a todo task', async () => {
    const { wrapper } = await mountRow(makeTask({ status: 'todo' }))

    await wrapper.find('[data-testid="complete-toggle"]').trigger('click')

    expect(wrapper.emitted('changeStatus')).toEqual([[TASK_ID, 'done']])
  })

  // Mandatory 2: on a done task the toggle returns it to todo.
  it('sends todo from the complete toggle of a done task', async () => {
    const { wrapper } = await mountRow(makeTask({ status: 'done' }))

    await wrapper.find('[data-testid="complete-toggle"]').trigger('click')

    expect(wrapper.emitted('changeStatus')).toEqual([[TASK_ID, 'todo']])
  })

  // Mandatory 2: a done task is struck through and the row is muted.
  it('strikes through the title and shows the filled check when done', async () => {
    const done = await mountRow(makeTask({ status: 'done' }))
    const todo = await mountRow(makeTask({ status: 'todo' }))

    expect(done.wrapper.find('[data-testid="task-title"]').classes()).toContain('line-through')
    expect(done.wrapper.find('[data-testid="complete-toggle"]').attributes('aria-pressed')).toBe('true')
    expect(done.wrapper.find('[data-testid="complete-toggle"]').classes()).toContain('bg-success')

    expect(todo.wrapper.find('[data-testid="task-title"]').classes()).not.toContain('line-through')
    expect(todo.wrapper.find('[data-testid="complete-toggle"]').attributes('aria-pressed')).toBe('false')
    expect(todo.wrapper.find('[data-testid="complete-toggle"]').classes()).not.toContain('bg-success')
  })

  // Mandatory 2 (row level): a disabled (busy) toggle emits nothing.
  it('does not toggle while busy', async () => {
    const { wrapper } = await mountRow(makeTask(), { busy: true })

    expect(wrapper.find('[data-testid="complete-toggle"]').attributes('disabled')).toBeDefined()
    await wrapper.find('[data-testid="complete-toggle"]').trigger('click')

    expect(wrapper.emitted('changeStatus')).toBeUndefined()
  })

  it('changes the status from the select pill', async () => {
    const { wrapper } = await mountRow(makeTask({ status: 'todo' }))

    await wrapper.find('[data-testid="status-select"]').setValue('inProgress')

    expect(wrapper.emitted('changeStatus')).toEqual([[TASK_ID, 'inProgress']])
  })

  it('does not emit when the status select keeps its value', async () => {
    const { wrapper } = await mountRow(makeTask({ status: 'todo' }))

    await wrapper.find('[data-testid="status-select"]').setValue('todo')

    expect(wrapper.emitted('changeStatus')).toBeUndefined()
  })

  // Mandatory 3: one tone class per priority.
  it.each([
    ['low', 'muted'],
    ['medium', 'info'],
    ['high', 'warning'],
    ['urgent', 'danger'],
  ] as const)('tones the %s priority badge as %s', async (priority, tone) => {
    const { wrapper } = await mountRow(makeTask({ priority }))

    const badge = wrapper.find(`[data-testid="task-priority-${priority}"]`)
    expect(badge.exists()).toBe(true)
    expect(badge.attributes('data-tone')).toBe(tone)
  })

  // Mandatory 3: the due date text and the relative badges.
  it('shows the due date text', async () => {
    const { wrapper } = await mountRow(makeTask({ dueDate: '2026-12-05' }))

    expect(wrapper.find('[data-testid="task-due"]').text()).toContain('Due')
    expect(wrapper.find('[data-testid="task-due"]').text()).toContain('2026')
    expect(wrapper.find('[data-testid="badge-overdue"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="badge-today"]').exists()).toBe(false)
  })

  it('shows the Overdue badge (danger) for an overdue task', async () => {
    const { wrapper } = await mountRow(makeTask({ dueDate: '2020-01-01', isOverdue: true }))

    const badge = wrapper.find('[data-testid="badge-overdue"]')
    expect(badge.text()).toBe('Overdue')
    expect(badge.attributes('data-tone')).toBe('danger')
    expect(wrapper.find('[data-testid="badge-today"]').exists()).toBe(false)
  })

  it('shows the Today badge (warning) for a task due today', async () => {
    const { wrapper } = await mountRow(makeTask({ dueDate: todayLocalIsoDate() }))

    const badge = wrapper.find('[data-testid="badge-today"]')
    expect(badge.text()).toBe('Today')
    expect(badge.attributes('data-tone')).toBe('warning')
    expect(wrapper.find('[data-testid="badge-overdue"]').exists()).toBe(false)
  })

  // Mandatory 4: delete asks first, cancel calls nothing, confirm emits.
  it('asks for confirmation before deleting and cancels without emitting', async () => {
    const { wrapper } = await mountRow()

    expect(wrapper.find('[data-testid="delete-button"]').attributes('aria-label')).toBe(
      'Delete Write the report',
    )
    await wrapper.find('[data-testid="delete-button"]').trigger('click')
    expect(wrapper.find('[data-testid="delete-confirmation"]').exists()).toBe(true)
    expect(wrapper.emitted('delete')).toBeUndefined()

    await wrapper.find('[data-testid="delete-cancel"]').trigger('click')
    expect(wrapper.find('[data-testid="delete-confirmation"]').exists()).toBe(false)
    expect(wrapper.emitted('delete')).toBeUndefined()
  })

  it('emits delete after the confirmation', async () => {
    const { wrapper } = await mountRow()

    await wrapper.find('[data-testid="delete-button"]').trigger('click')
    await wrapper.find('[data-testid="delete-confirm"]').trigger('click')

    expect(wrapper.emitted('delete')).toEqual([[TASK_ID]])
  })

  // The edit icon opens the edit route (the modal lives there).
  it('opens the edit route from the pencil button', async () => {
    const { wrapper, router } = await mountRow()

    expect(wrapper.find('[data-testid="edit-button"]').attributes('aria-label')).toBe(
      'Edit Write the report',
    )
    await wrapper.find('[data-testid="edit-button"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.fullPath).toBe(`/tasks/${TASK_ID}/edit`)
  })

  // Mandatory 7 (row level): hostile text stays text.
  it('renders a hostile title and description literally', async () => {
    const hostile = '<img src=x onerror=alert(1)> <script>alert(2)</script>'
    const { wrapper } = await mountRow(makeTask({ title: hostile, description: hostile }))

    expect(wrapper.find('[data-testid="task-title"]').text()).toBe(hostile)
    expect(wrapper.find('[data-testid="task-description"]').text()).toBe(hostile)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  // The toast queue is rendered by the shell; the row itself must not show one.
  it('shows no toast on its own', async () => {
    await mountRow()

    expect(useToast().toasts).toHaveLength(0)
  })
})
