import { ref } from 'vue'
import { defineStore } from 'pinia'
import {
  createCategory,
  deleteCategory,
  listCategories,
  updateCategory,
  type Category,
  type CategoryInput,
} from '../services/categoriesApi'
import { toApiError } from './tasks'
import type { ApiError } from '../services/http'

/**
 * The category store: the list plus one guarded mutation per category.
 * Loads are sequenced like the task list, so a slow older answer cannot win.
 */
export const useCategoriesStore = defineStore('categories', () => {
  const items = ref<Category[]>([])
  const loading = ref(false)
  const error = ref<ApiError | null>(null)
  const loaded = ref(false)
  const pendingMutations = ref<Record<string, boolean>>({})

  let loadSequence = 0

  function isPending(key: string): boolean {
    return pendingMutations.value[key] === true
  }

  async function load(): Promise<void> {
    const sequence = ++loadSequence
    loading.value = true
    error.value = null

    try {
      const result = await listCategories()
      if (sequence !== loadSequence) {
        return
      }
      items.value = [...result].sort((left, right) =>
        left.name.localeCompare(right.name, undefined, { sensitivity: 'base' }),
      )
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

    pendingMutations.value = { ...pendingMutations.value, [key]: true }
    try {
      return await action()
    } finally {
      const { [key]: _done, ...rest } = pendingMutations.value
      pendingMutations.value = rest
    }
  }

  async function create(input: CategoryInput): Promise<Category> {
    return runMutation('create', async () => {
      const created = await createCategory(input)
      insertSorted(created)
      return created
    })
  }

  async function update(id: string, input: CategoryInput): Promise<Category> {
    return runMutation(`update:${id}`, async () => {
      const updated = await updateCategory(id, input)
      items.value = items.value
        .map((item) => (item.id === updated.id ? updated : item))
        .sort((left, right) => left.name.localeCompare(right.name, undefined, { sensitivity: 'base' }))
      return updated
    })
  }

  async function remove(id: string): Promise<void> {
    return runMutation(`delete:${id}`, async () => {
      await deleteCategory(id)
      items.value = items.value.filter((item) => item.id !== id)
    })
  }

  function insertSorted(category: Category): void {
    items.value = [...items.value, category].sort((left, right) =>
      left.name.localeCompare(right.name, undefined, { sensitivity: 'base' }),
    )
  }

  function byId(id: string | null): Category | undefined {
    return id ? items.value.find((item) => item.id === id) : undefined
  }

  return {
    items,
    loading,
    error,
    loaded,
    pendingMutations,
    isPending,
    load,
    create,
    update,
    remove,
    byId,
  }
})
