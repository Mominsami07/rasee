import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, type Router } from 'vue-router'
import { createPinia, setActivePinia } from 'pinia'
import TaskListView from '../TaskListView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  changeTaskStatus,
  deleteTask,
  listTasks,
  todayLocalIsoDate,
  type Task,
  type TaskPage,
} from '../../../services/tasksApi'
import { listCategories } from '../../../services/categoriesApi'
import { useSyncStore } from '../../../stores/sync'
import { resetToasts, useToast } from '../../../ui/useToast'

vi.mock('../../../services/tasksApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/tasksApi')>()
  return {
    ...actual,
    listTasks: vi.fn(),
    changeTaskStatus: vi.fn(),
    deleteTask: vi.fn(),
  }
})

vi.mock('../../../services/categoriesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/categoriesApi')>()
  return { ...actual, listCategories: vi.fn() }
})

const listTasksMock = vi.mocked(listTasks)
const TASK_ID = '11111111-1111-1111-1111-111111111111'

function makeTask(overrides: Partial<Task> = {}): Task {
  return {
    id: TASK_ID,
    title: 'Write the report',
    description: null,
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

function makePage(items: Task[], overrides: Partial<TaskPage> = {}): TaskPage {
  return { items, page: 1, pageSize: 20, totalCount: items.length, ...overrides }
}

async function mountAt(
  path: string,
): Promise<{ wrapper: ReturnType<typeof mount>; router: Router }> {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(TaskListView, {
    attachTo: document.body,
    global: { plugins: [router, createPinia()] },
  })
  await flushPromises()
  return { wrapper, router }
}

describe('TaskListView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    resetToasts()
    setActivePinia(createPinia())
    vi.mocked(listCategories).mockResolvedValue([])
    listTasksMock.mockResolvedValue(makePage([]))
  })

  afterEach(() => {
    document.body.innerHTML = ''
  })

  // --- Header -------------------------------------------------------------
  it('shows the page title, the sub line and the two header actions', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask()], { totalCount: 7 }))
    const { wrapper } = await mountAt('/tasks')

    expect(wrapper.find('h1').text()).toBe('Tasks')
    expect(wrapper.find('[data-testid="tasks-subline"]').text()).toBe('7 tasks · page 1 of 1')
    expect(wrapper.find('[data-testid="categories-link"]').attributes('href')).toBe('/tasks/categories')
    expect(wrapper.find('[data-testid="new-task-link"]').attributes('href')).toBe('/tasks/new')
    expect(wrapper.find('[data-testid="new-task-link"]').text()).toContain('New task')
  })

  // --- Filter bar (mandatory 1) --------------------------------------------
  it('writes a status filter to the URL and keeps it on reload', async () => {
    const { wrapper, router } = await mountAt('/tasks')

    const pills = wrapper.findAll('[data-testid="status-filter"] [data-testid="filter-pill"]')
    await pills[1].trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.query.status).toBe('inProgress')
    expect(listTasksMock).toHaveBeenLastCalledWith(
      expect.objectContaining({ statuses: ['inProgress'] }),
    )

    // A fresh mount at the same URL restores the filter (reload / back-forward).
    const restored = await mountAt('/tasks?status=inProgress')
    const restoredPills = restored.wrapper.findAll(
      '[data-testid="status-filter"] [data-testid="filter-pill"]',
    )
    expect(restoredPills[1].attributes('aria-pressed')).toBe('true')
    expect(restored.wrapper.findAll('[data-testid="status-filter"] [data-testid="filter-pill"]')[0].attributes('aria-pressed')).toBe('false')
    expect(listTasksMock).toHaveBeenLastCalledWith(
      expect.objectContaining({ statuses: ['inProgress'] }),
    )
  })

  it('toggles status pills: a second click removes the filter (multi-select)', async () => {
    const { wrapper, router } = await mountAt('/tasks')

    const pills = wrapper.findAll('[data-testid="status-filter"] [data-testid="filter-pill"]')
    await pills[0].trigger('click')
    await flushPromises()
    await pills[2].trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.query.status).toBe('todo,done')

    await pills[0].trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.query.status).toBe('done')
  })

  it('writes priority, category, sort and overdue to the URL', async () => {
    vi.mocked(listCategories).mockResolvedValue([
      { id: 'cat-1', name: 'Work', color: null, createdAtUtc: '2026-12-01T10:00:00Z' },
    ])
    const { wrapper, router } = await mountAt('/tasks')

    await wrapper.findAll('[data-testid="priority-filter"] [data-testid="filter-pill"]')[3].trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.query.priority).toBe('urgent')

    const selects = wrapper.findAll('[data-testid="select-pill"]')
    await selects[0].setValue('cat-1')
    await flushPromises()
    expect(router.currentRoute.value.query.categoryId).toBe('cat-1')

    await selects[1].setValue('priority')
    await flushPromises()
    expect(router.currentRoute.value.query.sortBy).toBe('priority')

    await selects[2].setValue('desc')
    await flushPromises()
    expect(router.currentRoute.value.query.sortDir).toBe('desc')

    await wrapper.find('[data-testid="overdue-filter"]').trigger('click')
    await flushPromises()
    expect(router.currentRoute.value.query.overdue).toBe('true')
  })

  it('offers the three sort fields of the design and keeps a URL sort field', async () => {
    const { wrapper } = await mountAt('/tasks?sortBy=status')

    const options = wrapper.findAll('[data-testid="sort-by"] option').map((option) => option.text())
    expect(options.slice(0, 4)).toEqual(['Due date', 'Priority', 'Created', 'Title'])
    expect(options).toContain('Status')
  })

  it('debounces the search input before it reaches the URL', async () => {
    vi.useFakeTimers()
    try {
      const router = createAppRouter(createMemoryHistory())
      await router.push('/tasks')
      await router.isReady()
      const wrapper = mount(TaskListView, { global: { plugins: [router, createPinia()] } })
      await flushPromises()

      await wrapper.find('[data-testid="search-input"] input').setValue('rep')
      await wrapper.find('[data-testid="search-input"] input').setValue('report')
      expect(router.currentRoute.value.query.search).toBeUndefined()

      await vi.advanceTimersByTimeAsync(299)
      expect(router.currentRoute.value.query.search).toBeUndefined()

      await vi.advanceTimersByTimeAsync(1)
      await flushPromises()
      expect(router.currentRoute.value.query.search).toBe('report')
    } finally {
      vi.useRealTimers()
    }
  })

  it('clears the search from the search field', async () => {
    const { wrapper, router } = await mountAt('/tasks?search=report')

    await wrapper.find('[data-testid="search-input"] button[aria-label="Clear search"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.query.search).toBeUndefined()
  })

  it('clears every filter from the empty state (the query is emptied)', async () => {
    listTasksMock.mockResolvedValue(makePage([]))
    const { wrapper, router } = await mountAt('/tasks?status=done&priority=high&overdue=true&search=x&page=2')

    await wrapper.find('[data-testid="empty-clear-filters"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.query).toEqual({})
  })

  it('clears every filter from the filter bar', async () => {
    const { wrapper, router } = await mountAt('/tasks?status=done&sortBy=title')

    await wrapper.find('[data-testid="clear-filters"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.query).toEqual({})
  })

  it('restores priority, overdue, sorting and paging from the URL', async () => {
    await mountAt('/tasks?priority=high,urgent&overdue=true&sortBy=title&sortDir=desc&page=3&pageSize=10')

    expect(listTasksMock).toHaveBeenLastCalledWith({
      statuses: [],
      priorities: ['high', 'urgent'],
      categoryId: null,
      overdueOnly: true,
      search: '',
      sortBy: 'title',
      sortDir: 'desc',
      page: 3,
      pageSize: 10,
    })
  })

  // --- Row actions (mandatory 2 at view level) ----------------------------
  it('reverts the row and shows a toast when a status change fails', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask({ status: 'todo' })]))
    vi.mocked(changeTaskStatus).mockRejectedValue(new ApiError('Status rejected', { status: 400 }))
    const { wrapper } = await mountAt('/tasks')

    await wrapper.find('[data-testid="complete-toggle"]').trigger('click')
    await flushPromises()

    expect(changeTaskStatus).toHaveBeenCalledWith(TASK_ID, 'done')
    // The store keeps the old row: the toggle is still unchecked.
    expect(wrapper.find('[data-testid="complete-toggle"]').attributes('aria-pressed')).toBe('false')
    expect(wrapper.find('[data-testid="task-title"]').classes()).not.toContain('line-through')
    expect(useToast().toasts.map((toast) => toast.text)).toContain('Status rejected')
    expect(useToast().toasts[0].tone).toBe('danger')
  })

  it('marks tasks and plan stale after a successful status change', async () => {
    const task = makeTask({ status: 'todo' })
    listTasksMock.mockResolvedValue(makePage([task]))
    vi.mocked(changeTaskStatus).mockResolvedValue({ ...task, status: 'done' })
    const { wrapper } = await mountAt('/tasks')
    const sync = useSyncStore()

    await wrapper.find('[data-testid="complete-toggle"]').trigger('click')
    await flushPromises()

    expect(changeTaskStatus).toHaveBeenCalledWith(TASK_ID, 'done')
    expect(sync.isStale('tasks')).toBe(true)
    expect(sync.isStale('plan')).toBe(true)
    expect(useToast().toasts).toHaveLength(0)
    // The server's answer replaced the row: struck through now.
    expect(wrapper.find('[data-testid="task-title"]').classes()).toContain('line-through')
  })

  it('changes the status from the select pill', async () => {
    const task = makeTask({ status: 'todo' })
    listTasksMock.mockResolvedValue(makePage([task]))
    vi.mocked(changeTaskStatus).mockResolvedValue({ ...task, status: 'cancelled' })
    const { wrapper } = await mountAt('/tasks')

    await wrapper.find('[data-testid="status-select"]').setValue('cancelled')
    await flushPromises()

    expect(changeTaskStatus).toHaveBeenCalledWith(TASK_ID, 'cancelled')
  })

  // --- Delete (mandatory 4 at view level) ---------------------------------
  it('deletes only after the confirmation and refreshes the list', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask()], { totalCount: 1 }))
    vi.mocked(deleteTask).mockResolvedValue(undefined)
    const { wrapper, router } = await mountAt('/tasks')

    await wrapper.find('[data-testid="delete-button"]').trigger('click')
    expect(deleteTask).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="delete-confirm"]').trigger('click')
    await flushPromises()

    expect(deleteTask).toHaveBeenCalledWith(TASK_ID)
    // The deleted row is gone and the header count follows.
    expect(wrapper.find(`[data-testid="task-row-${TASK_ID}"]`).exists()).toBe(false)
    expect(wrapper.find('[data-testid="tasks-subline"]').text()).toBe('0 tasks · page 1 of 1')
    expect(router.currentRoute.value.path).toBe('/tasks')
    const sync = useSyncStore()
    expect(sync.isStale('tasks')).toBe(true)
    expect(sync.isStale('plan')).toBe(true)
  })

  it('shows a toast when the delete fails', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask()]))
    vi.mocked(deleteTask).mockRejectedValue(new ApiError('Cannot delete', { status: 500 }))
    const { wrapper } = await mountAt('/tasks')

    await wrapper.find('[data-testid="delete-button"]').trigger('click')
    await wrapper.find('[data-testid="delete-confirm"]').trigger('click')
    await flushPromises()

    expect(useToast().toasts.map((toast) => toast.text)).toContain('Cannot delete')
    expect(wrapper.find(`[data-testid="task-row-${TASK_ID}"]`).exists()).toBe(true)
  })

  // --- List states (mandatory 6) -----------------------------------------
  it('shows the loading skeleton while the request is pending', async () => {
    listTasksMock.mockReturnValue(new Promise<TaskPage>(() => {}))
    const { wrapper } = await mountAt('/tasks')

    expect(wrapper.find('[data-testid="list-skeleton"]').exists()).toBe(true)
    expect(wrapper.findAll('[data-testid="skeleton-row"]')).toHaveLength(4)
    expect(wrapper.find('[data-testid="list-status"]').text()).toContain('Loading tasks')
  })

  it('shows "No tasks yet" without filters and the filter empty state with them', async () => {
    const first = await mountAt('/tasks')
    expect(first.wrapper.find('[data-testid="list-empty"]').text()).toContain('No tasks yet')

    const second = await mountAt('/tasks?status=done')
    expect(second.wrapper.find('[data-testid="list-empty"]').text()).toContain(
      'No tasks match these filters',
    )
    expect(second.wrapper.find('[data-testid="empty-clear-filters"]').exists()).toBe(true)
  })

  it('shows the error state and retries', async () => {
    listTasksMock.mockRejectedValueOnce(new ApiError('Server exploded', { status: 500 }))
    const { wrapper } = await mountAt('/tasks')

    expect(wrapper.find('[data-testid="list-error"]').text()).toContain('Server exploded')

    listTasksMock.mockResolvedValue(makePage([makeTask()]))
    await wrapper.find('[data-testid="list-retry"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="list-error"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="task-list"]').exists()).toBe(true)
  })

  it('paginates through the URL', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask()], { totalCount: 45, page: 1, pageSize: 20 }))
    const { wrapper, router } = await mountAt('/tasks')

    expect(wrapper.find('[data-testid="page-prev"]').attributes('disabled')).toBeDefined()
    expect(wrapper.find('[data-testid="page-label"]').text()).toBe('Page 1 of 3')

    await wrapper.find('[data-testid="page-next"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.query.page).toBe('2')
  })

  // --- Row content --------------------------------------------------------
  it('renders a row with the description, status, priority, due date, today badge and category', async () => {
    listTasksMock.mockResolvedValue(
      makePage([
        makeTask({
          description: 'A short line',
          dueDate: todayLocalIsoDate(),
          priority: 'urgent',
          status: 'inProgress',
          categoryName: 'Work',
        }),
      ]),
    )
    const { wrapper } = await mountAt('/tasks')

    const row = wrapper.find(`[data-testid="task-row-${TASK_ID}"]`)
    expect(row.find('[data-testid="task-title"]').text()).toBe('Write the report')
    expect(row.find('[data-testid="task-description"]').text()).toBe('A short line')
    expect(row.find('[data-testid="task-status"]').text()).toBe('In progress')
    expect(row.find('[data-testid="task-priority-urgent"]').text()).toBe('Urgent')
    expect(row.find('[data-testid="task-due"]').exists()).toBe(true)
    expect(row.find('[data-testid="badge-today"]').text()).toBe('Today')
    expect(row.find('[data-testid="task-category"]').text()).toBe('Work')
  })

  // --- Hostile text (mandatory 7) ----------------------------------------
  it('renders hostile text in a task title and description literally', async () => {
    const hostile = '<img src=x onerror=alert(1)> <script>alert(2)</script>'
    listTasksMock.mockResolvedValue(makePage([makeTask({ title: hostile, description: hostile })]))
    const { wrapper } = await mountAt('/tasks')

    expect(wrapper.find('[data-testid="task-title"]').text()).toBe(hostile)
    expect(wrapper.find('[data-testid="task-description"]').text()).toBe(hostile)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  // --- Themes (mandatory 8) ----------------------------------------------
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    listTasksMock.mockResolvedValue(makePage([makeTask()]))
    document.documentElement.dataset.theme = theme
    try {
      const { wrapper } = await mountAt('/tasks')

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="tasks-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="task-filter-bar"]').exists()).toBe(true)
      expect(wrapper.find(`[data-testid="task-row-${TASK_ID}"]`).exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
