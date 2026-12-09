import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useTasksStore } from '../tasks'
import { useCategoriesStore } from '../categories'
import {
  changeTaskStatus,
  createTask,
  deleteTask,
  listTasks,
  updateTask,
  DEFAULT_TASK_QUERY,
  type Task,
  type TaskPage,
} from '../../services/tasksApi'
import { ApiError } from '../../services/http'
import {
  createCategory,
  deleteCategory,
  listCategories,
  updateCategory,
} from '../../services/categoriesApi'

vi.mock('../../services/tasksApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../services/tasksApi')>()
  return {
    ...actual,
    listTasks: vi.fn(),
    createTask: vi.fn(),
    updateTask: vi.fn(),
    changeTaskStatus: vi.fn(),
    deleteTask: vi.fn(),
  }
})

vi.mock('../../services/categoriesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../services/categoriesApi')>()
  return {
    ...actual,
    listCategories: vi.fn(),
    createCategory: vi.fn(),
    updateCategory: vi.fn(),
    deleteCategory: vi.fn(),
  }
})

const listTasksMock = vi.mocked(listTasks)
const createTaskMock = vi.mocked(createTask)
const changeTaskStatusMock = vi.mocked(changeTaskStatus)

function makeTask(overrides: Partial<Task> = {}): Task {
  return {
    id: '11111111-1111-1111-1111-111111111111',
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

describe('useTasksStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('loads the list with the current query and keeps paging metadata', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask()], { totalCount: 5, page: 2, pageSize: 2 }))
    const store = useTasksStore()

    await store.load({ ...DEFAULT_TASK_QUERY, statuses: ['todo'], page: 2, pageSize: 2 })

    expect(listTasksMock).toHaveBeenCalledWith(
      expect.objectContaining({ statuses: ['todo'], page: 2, pageSize: 2 }),
    )
    expect(store.items).toHaveLength(1)
    expect(store.totalCount).toBe(5)
    expect(store.page).toBe(2)
    expect(store.pageSize).toBe(2)
    expect(store.loaded).toBe(true)
    expect(store.loading).toBe(false)
  })

  it('keeps the newest list when an older response arrives late', async () => {
    const older = makeTask({ id: 'older', title: 'Older task' })
    const newer = makeTask({ id: 'newer', title: 'Newer task' })

    let resolveOlder: (page: TaskPage) => void = () => {}
    listTasksMock
      .mockImplementationOnce(() => new Promise<TaskPage>((resolve) => (resolveOlder = resolve)))
      .mockResolvedValueOnce(makePage([newer]))

    const store = useTasksStore()
    const first = store.load({ ...DEFAULT_TASK_QUERY, search: 'old' })
    const second = store.load({ ...DEFAULT_TASK_QUERY, search: 'new' })
    await second

    // The slow, older request answers last but must not overwrite the newer list.
    resolveOlder(makePage([older]))
    await first

    expect(store.items.map((item) => item.id)).toEqual(['newer'])
    expect(store.query.search).toBe('new')
    expect(store.loading).toBe(false)
  })

  it('stores an ApiError when the list fails', async () => {
    listTasksMock.mockRejectedValue(new ApiError('Server error', { status: 500 }))
    const store = useTasksStore()

    await store.load()

    expect(store.error?.status).toBe(500)
    expect(store.items).toEqual([])
    expect(store.loading).toBe(false)
  })

  it('ignores a stale failure after a newer load succeeded', async () => {
    let rejectOlder: (error: unknown) => void = () => {}
    listTasksMock
      .mockImplementationOnce(() => new Promise<TaskPage>((_resolve, reject) => (rejectOlder = reject)))
      .mockResolvedValueOnce(makePage([makeTask({ id: 'newer' })]))

    const store = useTasksStore()
    const first = store.load({ ...DEFAULT_TASK_QUERY, search: 'old' })
    await store.load({ ...DEFAULT_TASK_QUERY, search: 'new' })

    rejectOlder(new ApiError('boom', { status: 500 }))
    await first

    expect(store.error).toBeNull()
    expect(store.items.map((item) => item.id)).toEqual(['newer'])
  })

  it('applies a status change to the row', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask({ status: 'todo' })]))
    changeTaskStatusMock.mockResolvedValue(makeTask({ status: 'done' }))
    const store = useTasksStore()
    await store.load()

    await store.setStatus('11111111-1111-1111-1111-111111111111', 'done')

    expect(changeTaskStatusMock).toHaveBeenCalledWith(
      '11111111-1111-1111-1111-111111111111',
      'done',
    )
    expect(store.items[0].status).toBe('done')
  })

  it('does not start the same mutation twice (double-submit guard)', async () => {
    let resolveCreate: (task: Task) => void = () => {}
    createTaskMock.mockImplementation(() => new Promise<Task>((resolve) => (resolveCreate = resolve)))
    const store = useTasksStore()
    const input = {
      title: 'New',
      description: null,
      status: 'todo' as const,
      priority: 'low' as const,
      dueDate: null,
      categoryId: null,
    }

    const first = store.create(input)
    expect(store.isPending('create')).toBe(true)

    await expect(store.create(input)).rejects.toThrow(/already in flight/)
    expect(createTaskMock).toHaveBeenCalledTimes(1)

    resolveCreate(makeTask({ title: 'New' }))
    await first
    expect(store.isPending('create')).toBe(false)
  })

  it('removes a task and decrements the total', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask({ id: 'a' }), makeTask({ id: 'b' })], { totalCount: 2 }))
    vi.mocked(deleteTask).mockResolvedValue(undefined)
    const store = useTasksStore()
    await store.load()

    await store.remove('a')

    expect(store.items.map((item) => item.id)).toEqual(['b'])
    expect(store.totalCount).toBe(1)
  })

  it('resets to the defaults', async () => {
    listTasksMock.mockResolvedValue(makePage([makeTask()], { totalCount: 1 }))
    const store = useTasksStore()
    await store.load({ ...DEFAULT_TASK_QUERY, search: 'x' })

    store.reset()

    expect(store.items).toEqual([])
    expect(store.query).toEqual(DEFAULT_TASK_QUERY)
    expect(store.loaded).toBe(false)
  })
})

describe('useCategoriesStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('loads categories sorted by name', async () => {
    vi.mocked(listCategories).mockResolvedValue([
      { id: '2', name: 'work', color: null, createdAtUtc: '' },
      { id: '1', name: 'Home', color: null, createdAtUtc: '' },
    ])
    const store = useCategoriesStore()

    await store.load()

    expect(store.items.map((item) => item.name)).toEqual(['Home', 'work'])
  })

  it('adds a created category in name order', async () => {
    vi.mocked(listCategories).mockResolvedValue([{ id: '1', name: 'Home', color: null, createdAtUtc: '' }])
    vi.mocked(createCategory).mockResolvedValue({ id: '2', name: 'Admin', color: '#000000', createdAtUtc: '' })
    const store = useCategoriesStore()
    await store.load()

    await store.create({ name: 'Admin', color: '#000000' })

    expect(store.items.map((item) => item.name)).toEqual(['Admin', 'Home'])
  })

  it('keeps the list when a rename fails with a duplicate name', async () => {
    vi.mocked(listCategories).mockResolvedValue([{ id: '1', name: 'Home', color: null, createdAtUtc: '' }])
    vi.mocked(updateCategory).mockRejectedValue(
      new ApiError('duplicate', { status: 400, errors: { name: ['A category with this name already exists.'] } }),
    )
    const store = useCategoriesStore()
    await store.load()

    await expect(store.update('1', { name: 'Work', color: null })).rejects.toBeInstanceOf(ApiError)
    expect(store.items[0].name).toBe('Home')
  })

  it('drops a deleted category', async () => {
    vi.mocked(listCategories).mockResolvedValue([
      { id: '1', name: 'Home', color: null, createdAtUtc: '' },
      { id: '2', name: 'Work', color: null, createdAtUtc: '' },
    ])
    vi.mocked(deleteCategory).mockResolvedValue(undefined)
    const store = useCategoriesStore()
    await store.load()

    await store.remove('1')

    expect(store.items.map((item) => item.name)).toEqual(['Work'])
  })
})
