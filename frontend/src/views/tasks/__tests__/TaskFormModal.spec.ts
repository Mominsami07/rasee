import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, type Router } from 'vue-router'
import { createPinia } from 'pinia'
import { nextTick } from 'vue'
import TaskListView from '../TaskListView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  createTask,
  getTask,
  listTasks,
  updateTask,
  type Task,
  type TaskInput,
} from '../../../services/tasksApi'
import { listCategories } from '../../../services/categoriesApi'

vi.mock('../../../services/tasksApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/tasksApi')>()
  return {
    ...actual,
    createTask: vi.fn(),
    getTask: vi.fn(),
    updateTask: vi.fn(),
    listTasks: vi.fn(),
    changeTaskStatus: vi.fn(),
    deleteTask: vi.fn(),
  }
})

vi.mock('../../../services/categoriesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/categoriesApi')>()
  return { ...actual, listCategories: vi.fn() }
})

const task: Task = {
  id: '11111111-1111-1111-1111-111111111111',
  title: 'Write the report',
  description: 'Quarterly numbers',
  status: 'inProgress',
  priority: 'high',
  dueDate: '2026-12-08',
  categoryId: null,
  categoryName: null,
  createdAtUtc: '2026-12-01T10:00:00Z',
  updatedAtUtc: '2026-12-02T10:00:00Z',
  completedAtUtc: null,
  isOverdue: false,
}

const validInput: TaskInput = {
  title: 'New task',
  description: null,
  status: 'todo',
  priority: 'medium',
  dueDate: null,
  categoryId: null,
}

/**
 * Mounts the list view at a path (the form routes render the list with the modal over it).
 * `from` is visited first, so the list has recorded its path before the modal opens.
 */
async function mountAt(path: string, from = '/tasks'): Promise<{ wrapper: ReturnType<typeof mount>; router: Router }> {
  const router = createAppRouter(createMemoryHistory())
  await router.push(from)
  await router.isReady()

  const wrapper = mount(TaskListView, {
    attachTo: document.body,
    global: { plugins: [router, createPinia()] },
  })
  await flushPromises()

  if (path !== from) {
    await router.push(path)
    await flushPromises()
  }
  return { wrapper, router }
}

/** The modal is teleported to <body>: its elements are found in the document. */
function dom(selector: string): DOMWrapper<Element> {
  const element = document.querySelector(selector)
  if (!element) {
    throw new Error(`No element matches ${selector}`)
  }
  return new DOMWrapper(element)
}

describe('TaskFormModal (over the task list)', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(listCategories).mockResolvedValue([])
    vi.mocked(listTasks).mockResolvedValue({ items: [], page: 1, pageSize: 20, totalCount: 0 })
  })

  afterEach(() => {
    document.body.innerHTML = ''
  })

  // Mandatory 5: /tasks/new opens the create modal over the list.
  it('opens the create modal over the list at /tasks/new', async () => {
    const { wrapper } = await mountAt('/tasks/new')

    // The list is still rendered underneath.
    expect(wrapper.find('[data-testid="tasks-view"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="new-task-link"]').exists()).toBe(true)

    const dialog = document.querySelector('[role="dialog"]') as HTMLElement
    expect(dialog).not.toBeNull()
    expect(dialog.getAttribute('aria-label')).toBe('New task')
    expect(dialog.querySelector('[data-testid="field-title"]')).not.toBeNull()
    // Nothing to prefill.
    expect((dialog.querySelector('[data-testid="field-title"]') as HTMLInputElement).value).toBe('')
  })

  // Mandatory 5: /tasks/:id/edit opens it filled from the task.
  it('opens the edit modal filled at /tasks/:id/edit', async () => {
    vi.mocked(getTask).mockResolvedValue(task)
    await mountAt(`/tasks/${task.id}/edit`)

    expect(getTask).toHaveBeenCalledWith(task.id)
    const dialog = document.querySelector('[role="dialog"]') as HTMLElement
    expect(dialog.getAttribute('aria-label')).toBe('Edit task')
    expect((dialog.querySelector('[data-testid="field-title"]') as HTMLInputElement).value).toBe(
      'Write the report',
    )
    expect(
      (dialog.querySelector('[data-testid="field-description"]') as HTMLTextAreaElement).value,
    ).toBe('Quarterly numbers')
    expect((dialog.querySelector('[data-testid="field-due-date"]') as HTMLInputElement).value).toBe(
      '2026-12-08',
    )
  })

  it('creates a task and returns to the list with its query', async () => {
    vi.mocked(createTask).mockResolvedValue(task)
    const { wrapper, router } = await mountAt('/tasks/new', '/tasks?status=done&page=2')

    await dom('[data-testid="field-title"]').setValue('New task')
    await dom('[data-testid="field-priority"]').setValue('urgent')
    await dom('form').trigger('submit')
    await flushPromises()

    expect(createTask).toHaveBeenCalledWith(
      expect.objectContaining({ title: 'New task', priority: 'urgent' }),
    )
    expect(router.currentRoute.value.fullPath).toBe('/tasks?status=done&page=2')
  })

  it('updates a task and returns to the list', async () => {
    vi.mocked(getTask).mockResolvedValue(task)
    vi.mocked(updateTask).mockResolvedValue({ ...task, title: 'Renamed' })
    const { wrapper, router } = await mountAt(`/tasks/${task.id}/edit`, '/tasks?page=2')

    await dom('[data-testid="field-title"]').setValue('Renamed')
    await dom('form').trigger('submit')
    await flushPromises()

    expect(updateTask).toHaveBeenCalledWith(task.id, expect.objectContaining({ title: 'Renamed' }))
    expect(router.currentRoute.value.fullPath).toBe('/tasks?page=2')
  })

  // Mandatory 5: several field errors shown at once from one 400.
  it('shows every field error of one 400 at once and focuses the first invalid field', async () => {
    vi.mocked(createTask).mockRejectedValue(
      new ApiError('validation', {
        status: 400,
        errors: {
          title: ['Title is required.'],
          dueDate: ['Due date must be a valid date in the format yyyy-MM-dd.'],
          priority: ['Priority is not a known value.'],
        },
      }),
    )
    const { wrapper } = await mountAt('/tasks/new')

    await dom('form').trigger('submit')
    await flushPromises()

    const dialog = document.querySelector('[role="dialog"]') as HTMLElement
    expect(dialog.querySelector('[data-testid="error-title"]')?.textContent).toContain('Title is required.')
    expect(dialog.querySelector('[data-testid="error-dueDate"]')?.textContent).toContain('Due date must be')
    expect(dialog.querySelector('[data-testid="error-priority"]')?.textContent).toContain('Priority is not')
    expect(dialog.querySelector('[data-testid="field-title"]')?.getAttribute('aria-invalid')).toBe('true')
    expect(document.activeElement).toBe(dialog.querySelector('[data-testid="field-title"]'))
  })

  it('shows body errors at the top of the modal', async () => {
    vi.mocked(createTask).mockRejectedValue(
      new ApiError('bad json', { status: 400, errors: { body: ['Request body must be valid JSON.'] } }),
    )
    const { wrapper } = await mountAt('/tasks/new')

    await dom('form').trigger('submit')
    await flushPromises()

    const alert = document.querySelector('[data-testid="body-errors"]') as HTMLElement
    expect(alert.textContent).toContain('Request body must be valid JSON.')
  })

  it('shows a non-validation failure as a body error', async () => {
    vi.mocked(createTask).mockRejectedValue(new ApiError('Cannot reach the API', { status: 0 }))
    const { wrapper } = await mountAt('/tasks/new')

    await dom('form').trigger('submit')
    await flushPromises()

    expect(document.querySelector('[data-testid="body-errors"]')?.textContent).toContain(
      'Cannot reach the API',
    )
  })

  it('disables the submit button while saving and ignores a second submit', async () => {
    let resolveCreate: (value: Task) => void = () => {}
    vi.mocked(createTask).mockImplementation(
      () => new Promise<Task>((resolve) => (resolveCreate = resolve)),
    )
    const { wrapper } = await mountAt('/tasks/new')

    await dom('[data-testid="field-title"]').setValue('New task')
    await dom('form').trigger('submit')
    await flushPromises()

    const button = dom('[data-testid="submit-button"]')
    expect(button.attributes('disabled')).toBeDefined()
    expect(button.text()).toContain('Saving')

    await dom('form').trigger('submit')
    expect(createTask).toHaveBeenCalledTimes(1)

    resolveCreate(task)
    await flushPromises()
  })

  it('trims values and sends null for empty optional fields', async () => {
    vi.mocked(createTask).mockResolvedValue(task)
    const { wrapper } = await mountAt('/tasks/new')

    await dom('[data-testid="field-title"]').setValue('  padded  ')
    await dom('[data-testid="field-description"]').setValue('   ')
    await dom('form').trigger('submit')
    await flushPromises()

    expect(createTask).toHaveBeenCalledWith({ ...validInput, title: 'padded', description: null })
  })

  // Mandatory 5: Esc closes and returns to /tasks with the same query, and the focus returns.
  it('closes on Esc, returns to /tasks with the same query and gives the focus back', async () => {
    const router = createAppRouter(createMemoryHistory())
    await router.push('/tasks?status=done&page=2')
    await router.isReady()
    const wrapper = mount(TaskListView, {
      attachTo: document.body,
      global: { plugins: [router, createPinia()] },
    })
    await flushPromises()

    const opener = wrapper.find('[data-testid="new-task-link"]').element as HTMLElement
    opener.focus()

    await router.push('/tasks/new')
    await flushPromises()
    await nextTick()
    expect(document.querySelector('[role="dialog"]')).not.toBeNull()
    expect(document.activeElement?.getAttribute('data-testid')).toBe('field-title')

    document
      .querySelector('[role="dialog"]')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))
    await flushPromises()
    await nextTick()
    await nextTick()

    expect(router.currentRoute.value.fullPath).toBe('/tasks?status=done&page=2')
    await flushPromises()
    expect(document.querySelector('[role="dialog"]')).toBeNull()
    expect(document.activeElement).toBe(wrapper.find('[data-testid="new-task-link"]').element)
  })

  it('closes from the Cancel button', async () => {
    const router = createAppRouter(createMemoryHistory())
    await router.push('/tasks?priority=high')
    await router.isReady()
    mount(TaskListView, { attachTo: document.body, global: { plugins: [router, createPinia()] } })
    await flushPromises()
    await router.push('/tasks/new')
    await flushPromises()

    await dom('[data-testid="modal-cancel"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.fullPath).toBe('/tasks?priority=high')
  })

  it('shows "Task not found" in the modal on a 404', async () => {
    vi.mocked(getTask).mockRejectedValue(new ApiError('Task not found.', { status: 404 }))
    await mountAt('/tasks/missing/edit')

    expect(document.querySelector('[data-testid="task-not-found"]')?.textContent).toContain(
      'Task not found',
    )
  })

  it('shows a load error with a retry for other failures', async () => {
    vi.mocked(getTask).mockRejectedValueOnce(new ApiError('Server down', { status: 500 }))
    const { wrapper } = await mountAt(`/tasks/${task.id}/edit`)

    expect(document.querySelector('[data-testid="task-load-error"]')?.textContent).toContain('Server down')

    vi.mocked(getTask).mockResolvedValue(task)
    await dom('[data-testid="task-load-error"] button').trigger('click')
    await flushPromises()

    expect(document.querySelector('[data-testid="field-title"]')).not.toBeNull()
  })
})
