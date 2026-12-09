import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import type { ApiError } from '../services/http'
import {
  MEMORY_CATEGORIES,
  createMemoryItem,
  deleteMemoryItem,
  listMemoryItems,
  updateMemoryItem,
  type MemoryCategory,
  type MemoryInput,
  type MemoryItem,
} from '../services/memoryApi'
import { toApiError } from './tasks'

/**
 * The display order of the notes: category (preference, person, routine, other), then pinned
 * first, then newest. The API already sorts pinned first and newest; the store re-sorts so a
 * created, pinned or edited item keeps its place without a reload.
 */
export function sortMemoryItems(items: readonly MemoryItem[]): MemoryItem[] {
  return [...items].sort((left, right) => {
    const byCategory =
      MEMORY_CATEGORIES.indexOf(left.category) - MEMORY_CATEGORIES.indexOf(right.category)
    if (byCategory !== 0) {
      return byCategory
    }
    if (left.pinned !== right.pinned) {
      return left.pinned ? -1 : 1
    }
    const byDate = right.createdAtUtc.localeCompare(left.createdAtUtc)
    return byDate !== 0 ? byDate : left.id.localeCompare(right.id)
  })
}

/** One category's notes, in display order; every category is present (possibly empty). */
export interface MemoryGroup {
  category: MemoryCategory
  items: MemoryItem[]
}

export function groupMemoryItems(items: readonly MemoryItem[]): MemoryGroup[] {
  const sorted = sortMemoryItems(items)
  return MEMORY_CATEGORIES.map((category) => ({
    category,
    items: sorted.filter((item) => item.category === category),
  }))
}

/** The key of one in-flight operation (and of its kept error). */
export function memoryOperationKey(
  operation: 'create' | 'update' | 'pin' | 'delete',
  id?: string,
): string {
  return id === undefined ? operation : `${operation}:${id}`
}

/**
 * The memory store: the list plus one guarded operation per write, each keeping its own error.
 *
 * Loads are sequenced like the task list, so a slow older answer cannot win. A failed write never
 * changes the list (the server is the source of truth): its error is kept under its operation key
 * until the next attempt or an explicit clear.
 */
export const useMemoryStore = defineStore('memory', () => {
  const items = ref<MemoryItem[]>([])
  const loading = ref(false)
  const error = ref<ApiError | null>(null)
  const loaded = ref(false)
  const pendingMutations = ref<Record<string, boolean>>({})
  const operationErrors = ref<Record<string, ApiError | undefined>>({})

  let loadSequence = 0

  const count = computed(() => items.value.length)

  /** The notes grouped by category in display order (pinned first inside each group). */
  const groups = computed<MemoryGroup[]>(() => groupMemoryItems(items.value))

  function isPending(key: string): boolean {
    return pendingMutations.value[key] === true
  }

  function errorFor(key: string): ApiError | null {
    return operationErrors.value[key] ?? null
  }

  function clearError(key: string): void {
    const { [key]: _cleared, ...rest } = operationErrors.value
    operationErrors.value = rest
  }

  async function load(): Promise<void> {
    const sequence = ++loadSequence
    loading.value = true
    error.value = null

    try {
      const result = await listMemoryItems()
      if (sequence !== loadSequence) {
        return
      }
      items.value = sortMemoryItems(result)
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
      throw new Error(`A '${key}' request is already in flight.`)
    }

    clearError(key)
    pendingMutations.value = { ...pendingMutations.value, [key]: true }
    try {
      return await action()
    } catch (caught) {
      operationErrors.value = { ...operationErrors.value, [key]: toApiError(caught) }
      throw caught
    } finally {
      const { [key]: _done, ...rest } = pendingMutations.value
      pendingMutations.value = rest
    }
  }

  async function create(input: MemoryInput): Promise<MemoryItem> {
    return runMutation(memoryOperationKey('create'), async () => {
      const created = await createMemoryItem(input)
      items.value = sortMemoryItems([...items.value.filter((item) => item.id !== created.id), created])
      return created
    })
  }

  async function update(id: string, input: MemoryInput): Promise<MemoryItem> {
    return runMutation(memoryOperationKey('update', id), async () => {
      const updated = await updateMemoryItem(id, input)
      replace(updated)
      return updated
    })
  }

  /** Pins or unpins a note: a full update with its current text and category. */
  async function setPinned(id: string, pinned: boolean): Promise<MemoryItem> {
    const item = items.value.find((entry) => entry.id === id)
    if (!item) {
      throw new Error('The note is not in the list.')
    }

    return runMutation(memoryOperationKey('pin', id), async () => {
      const updated = await updateMemoryItem(id, {
        text: item.text,
        category: item.category,
        pinned,
      })
      replace(updated)
      return updated
    })
  }

  async function remove(id: string): Promise<void> {
    return runMutation(memoryOperationKey('delete', id), async () => {
      await deleteMemoryItem(id)
      items.value = items.value.filter((item) => item.id !== id)
    })
  }

  function replace(updated: MemoryItem): void {
    items.value = sortMemoryItems(
      items.value.map((item) => (item.id === updated.id ? updated : item)),
    )
  }

  return {
    items,
    groups,
    count,
    loading,
    error,
    loaded,
    pendingMutations,
    operationErrors,
    isPending,
    errorFor,
    clearError,
    load,
    create,
    update,
    setPinned,
    remove,
  }
})
