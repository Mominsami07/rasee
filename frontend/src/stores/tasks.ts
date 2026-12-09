import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { ApiError } from '../services/http'
import {
  changeTaskStatus,
  createTask,
  deleteTask,
  listTasks,
  updateTask,
  DEFAULT_TASK_QUERY,
  type Task,
  type TaskInput,
  type TaskListQuery,
  type TaskStatus,
} from '../services/tasksApi'

/** Turns any thrown value into an ApiError, so a view can always read `status` and `errors`. */
export function toApiError(error: unknown): ApiError {
  if (error instanceof ApiError) {
    return error
  }
  return new ApiError(error instanceof Error ? error.message : 'Unexpected error.', { status: 0 })
}

/**
 * The task list store.
 *
 * Two guards:
 * - out-of-order responses: every load gets a sequence number; a response that is not the latest
 *   one (or belongs to a superseded query) is dropped, so a slow older list never overwrites a
 *   newer one;
 * - double submit: every mutating action ignores the call while the same action is in flight.
 */
export const useTasksStore = defineStore('tasks', () => {
  const items = ref<Task[]>([])
  const query = ref<TaskListQuery>({ ...DEFAULT_TASK_QUERY })
  const page = ref(1)
  const pageSize = ref(DEFAULT_TASK_QUERY.pageSize)
  const totalCount = ref(0)
  const loading = ref(false)
  const error = ref<ApiError | null>(null)
  /** True once a load has finished, so the empty state is not shown before the first answer. */
  const loaded = ref(false)
  /** Full path of the list as last shown (with its query), used to return to it from a form. */
  const lastListPath = ref<string | null>(null)

  let loadSequence = 0

  /** One in-flight mutation per key (`create`, `update:<id>`, `status:<id>`, `delete:<id>`). */
  const pendingMutations = ref<Record<string, boolean>>({})

  function isPending(key: string): boolean {
    return pendingMutations.value[key] === true
  }

  const anyMutationPending = computed(() => Object.keys(pendingMutations.value).length > 0)

  async function load(next: TaskListQuery = query.value): Promise<void> {
    const sequence = ++loadSequence
    query.value = { ...next, statuses: [...next.statuses], priorities: [...next.priorities] }
    loading.value = true
    error.value = null

    try {
      const result = await listTasks(query.value)
      if (sequence !== loadSequence) {
        // A newer load started meanwhile: this answer is stale.
        return
      }
      items.value = result.items
      page.value = result.page
      pageSize.value = result.pageSize
      totalCount.value = result.totalCount
      loaded.value = true
    } catch (caught) {
      if (sequence !== loadSequence) {
        return
      }
      error.value = toApiError(caught)
    } finally {
      if (sequence === loadSequence) {
        loading.value = false
      }
    }
  }

  async function runMutation<T>(key: string, action: () => Promise<T>): Promise<T> {
    if (isPending(key)) {
      throw new MutationInFlightError(key)
    }

    pendingMutations.value = { ...pendingMutations.value, [key]: true }
    try {
      return await action()
    } finally {
      const { [key]: _done, ...rest } = pendingMutations.value
      pendingMutations.value = rest
    }
  }

  async function create(input: TaskInput): Promise<Task> {
    return runMutation('create', () => createTask(input))
  }

  async function update(id: string, input: TaskInput): Promise<Task> {
    return runMutation(`update:${id}`, async () => {
      const updated = await updateTask(id, input)
      replaceItem(updated)
      return updated
    })
  }

  async function setStatus(id: string, status: TaskStatus): Promise<Task> {
    return runMutation(`status:${id}`, async () => {
      const updated = await changeTaskStatus(id, status)
      replaceItem(updated)
      return updated
    })
  }

  async function remove(id: string): Promise<void> {
    return runMutation(`delete:${id}`, async () => {
      await deleteTask(id)
      items.value = items.value.filter((item) => item.id !== id)
      totalCount.value = Math.max(0, totalCount.value - 1)
    })
  }

  function rememberListPath(path: string): void {
    lastListPath.value = path
  }

  function replaceItem(updated: Task): void {
    items.value = items.value.map((item) => (item.id === updated.id ? updated : item))
  }

  function reset(): void {
    items.value = []
    query.value = { ...DEFAULT_TASK_QUERY }
    page.value = 1
    pageSize.value = DEFAULT_TASK_QUERY.pageSize
    totalCount.value = 0
    loading.value = false
    error.value = null
    loaded.value = false
  }

  return {
    items,
    query,
    page,
    pageSize,
    totalCount,
    loading,
    error,
    loaded,
    lastListPath,
    rememberListPath,
    pendingMutations,
    anyMutationPending,
    isPending,
    load,
    create,
    update,
    setStatus,
    remove,
    reset,
  }
})

/** Thrown (and ignored by the UI) when the same action is already running. */
export class MutationInFlightError extends Error {
  constructor(key: string) {
    super(`A '${key}' request is already in flight.`)
    this.name = 'MutationInFlightError'
  }
}
