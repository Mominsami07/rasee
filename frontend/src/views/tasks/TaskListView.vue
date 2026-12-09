<script setup lang="ts">
/**
 * Task list at `/tasks` (design-tracking.md 3 R-03, image 4).
 *
 * The URL query string holds the whole list query (filters, sorting, paging): every control
 * writes to the URL and the view loads from it, so reload and back/forward restore the view.
 * `/tasks/new` and `/tasks/:id/edit` render the same view with the form modal over it, so
 * closing the modal returns to the list with the same query.
 *
 * Row actions (complete toggle, status select, delete) call the existing status/delete API
 * through the store; on failure a toast is shown and the row is put back (the store only
 * replaces a row with the server's answer, so a failed call leaves the old one), on success
 * the tasks and plan domains are marked stale.
 */
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import { ChevronLeft, ChevronRight, Plus } from 'lucide-vue-next'
import { useTasksStore } from '../../stores/tasks'
import { useCategoriesStore } from '../../stores/categories'
import { useSyncStore } from '../../stores/sync'
import {
  TASK_PRIORITIES,
  TASK_PRIORITY_LABELS,
  TASK_STATUSES,
  TASK_STATUS_LABELS,
  type TaskPriority,
  type TaskSortBy,
  type TaskStatus,
} from '../../services/tasksApi'
import { hasActiveFilters, pageCount, queryFromUrl } from '../../tasks/taskListUrl'
import TaskRow from '../../components/tasks/TaskRow.vue'
import TaskFormModal from '../../components/tasks/TaskFormModal.vue'
import SearchInput from '../../ui/SearchInput.vue'
import FilterPill from '../../ui/FilterPill.vue'
import SelectPill from '../../ui/SelectPill.vue'
import ToggleSwitch from '../../ui/ToggleSwitch.vue'
import BaseButton from '../../ui/BaseButton.vue'
import EmptyState from '../../ui/EmptyState.vue'
import IconButton from '../../ui/IconButton.vue'
import { useToast } from '../../ui/useToast'
import { ApiError } from '../../services/http'

const route = useRoute()
const router = useRouter()
const store = useTasksStore()
const categories = useCategoriesStore()
const sync = useSyncStore()
const { show: showToast } = useToast()
const { items, loading, error, totalCount, page, pageSize, loaded } = storeToRefs(store)

const query = computed(() => queryFromUrl(route.query))

const SEARCH_DEBOUNCE_MS = 300
const searchInput = ref(query.value.search)
const searchDebouncing = ref(false)
let searchTimer: ReturnType<typeof setTimeout> | null = null

/** What a filter control shows: the three sorts of the design (plus the URL's own value). */
const SORT_LABELS: Record<TaskSortBy, string> = {
  dueDate: 'Due date',
  priority: 'Priority',
  status: 'Status',
  createdAt: 'Created',
  updatedAt: 'Updated',
  title: 'Title',
}

const sortOptions = computed(() => {
  const fields: TaskSortBy[] = ['dueDate', 'priority', 'createdAt', 'title']
  if (!fields.includes(query.value.sortBy)) {
    fields.push(query.value.sortBy)
  }
  return fields.map((field) => ({ value: field, label: SORT_LABELS[field] }))
})

const directionOptions = [
  { value: 'asc', label: 'Ascending' },
  { value: 'desc', label: 'Descending' },
]

const categoryOptions = computed(() =>
  categories.items.map((category) => ({ value: category.id, label: category.name })),
)

const totalPages = computed(() => pageCount(totalCount.value, pageSize.value))
const filtered = computed(() => hasActiveFilters(query.value))
const rangeStart = computed(() =>
  totalCount.value === 0 ? 0 : (page.value - 1) * pageSize.value + 1,
)
const rangeEnd = computed(() => Math.min(page.value * pageSize.value, totalCount.value))

/** The sub line of the header: "7 tasks · page 1 of 1". */
const subLine = computed(
  () => `${totalCount.value} task${totalCount.value === 1 ? '' : 's'} · page ${page.value} of ${totalPages.value}`,
)

const statusSummary = computed(() => {
  if (loading.value) return 'Loading tasks…'
  if (error.value) return 'The task list could not be loaded.'
  if (items.value.length === 0) {
    return filtered.value ? 'No tasks match these filters.' : 'No tasks yet.'
  }
  return `${totalCount.value} task${totalCount.value === 1 ? '' : 's'}, page ${page.value} of ${totalPages.value}.`
})

/** Updates the URL query; page 1 is implicit, and resetting to a new query starts at page 1. */
function updateQuery(changes: Record<string, string | null>, options: { keepPage?: boolean } = {}) {
  const next: Record<string, string> = {}
  for (const [key, value] of Object.entries(route.query)) {
    const first = Array.isArray(value) ? value[0] : value
    if (typeof first === 'string') {
      next[key] = first
    }
  }
  for (const [key, value] of Object.entries(changes)) {
    if (value === null) {
      delete next[key]
    } else {
      next[key] = value
    }
  }
  if (!options.keepPage) {
    delete next.page
  }
  void router.push({ query: next })
}

function toggleStatus(status: TaskStatus) {
  const current = query.value.statuses
  const next = current.includes(status)
    ? current.filter((value) => value !== status)
    : [...current, status]
  updateQuery({ status: next.length > 0 ? next.join(',') : null })
}

function togglePriority(priority: TaskPriority) {
  const current = query.value.priorities
  const next = current.includes(priority)
    ? current.filter((value) => value !== priority)
    : [...current, priority]
  updateQuery({ priority: next.length > 0 ? next.join(',') : null })
}

function onCategoryChange(value: string) {
  updateQuery({ categoryId: value || null })
}

function onOverdueChange(value: boolean) {
  updateQuery({ overdue: value ? 'true' : null })
}

function onSortByChange(value: string) {
  updateQuery({ sortBy: value === 'dueDate' ? null : value })
}

function onSortDirChange(value: string) {
  updateQuery({ sortDir: value === 'asc' ? null : value })
}

function onSearchInput(value: string) {
  searchInput.value = value
  searchDebouncing.value = true
  if (searchTimer) {
    clearTimeout(searchTimer)
  }
  searchTimer = setTimeout(() => {
    searchTimer = null
    searchDebouncing.value = false
    const trimmed = searchInput.value.trim()
    if (trimmed !== query.value.search.trim()) {
      updateQuery({ search: trimmed || null })
    }
  }, SEARCH_DEBOUNCE_MS)
}

function onSearchClear() {
  if (searchTimer) {
    clearTimeout(searchTimer)
    searchTimer = null
  }
  searchDebouncing.value = false
  searchInput.value = ''
  if (query.value.search !== '') {
    updateQuery({ search: null })
  }
}

function clearFilters() {
  if (searchTimer) {
    clearTimeout(searchTimer)
    searchTimer = null
  }
  searchDebouncing.value = false
  searchInput.value = ''
  void router.push({ query: {} })
}

function goToPage(next: number) {
  const target = Math.min(Math.max(1, next), totalPages.value)
  updateQuery({ page: target === 1 ? null : String(target) }, { keepPage: true })
}

function retry() {
  void store.load(query.value)
}

/** The row actions: the server's answer replaces the row, then tasks and plan are stale. */
async function onChangeStatus(id: string, status: TaskStatus) {
  try {
    await store.setStatus(id, status)
    sync.markStale('tasks', 'plan')
  } catch (caught) {
    showToast(
      caught instanceof ApiError ? caught.message : 'The status could not be changed.',
      'danger',
    )
  }
}

async function onDelete(id: string) {
  try {
    await store.remove(id)
    sync.markStale('tasks', 'plan')
    // An emptied last page would otherwise show nothing: step back one page.
    if (items.value.length === 0 && page.value > 1) {
      goToPage(page.value - 1)
    }
  } catch (caught) {
    showToast(
      caught instanceof ApiError ? caught.message : 'The task could not be deleted.',
      'danger',
    )
  }
}

function isRowBusy(id: string): boolean {
  return store.isPending(`status:${id}`) || store.isPending(`delete:${id}`)
}

watch(
  () => route.query,
  () => {
    searchInput.value = query.value.search
    // Only the list route is remembered: the form routes are the list plus the modal, and
    // closing the modal must return to the list, not to the form.
    if (route.name === 'tasks') {
      store.rememberListPath(route.fullPath)
    }
    void store.load(query.value)
  },
  { immediate: true, deep: true },
)

onMounted(() => {
  if (!categories.loaded) {
    void categories.load()
  }
})

onBeforeUnmount(() => {
  if (searchTimer) {
    clearTimeout(searchTimer)
  }
})
</script>

<template>
  <section aria-labelledby="tasks-heading" class="mx-auto min-w-0 max-w-[960px]" data-testid="tasks-view">
    <header class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1
          id="tasks-heading"
          class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
        >
          Tasks
        </h1>
        <p class="mt-0.5 text-sm font-medium text-muted" data-testid="tasks-subline">
          {{ subLine }}
        </p>
      </div>
      <div class="flex shrink-0 items-center gap-2">
        <BaseButton variant="secondary" size="sm" to="/tasks/categories" data-testid="categories-link">
          Categories
        </BaseButton>
        <BaseButton size="sm" to="/tasks/new" data-testid="new-task-link">
          <Plus :size="14" aria-hidden="true" />
          New task
        </BaseButton>
      </div>
    </header>

    <div
      class="mt-5 rounded-xl border border-line bg-surface p-5 shadow-card"
      data-testid="task-filter-bar"
      role="search"
      aria-label="Filter tasks"
    >
      <SearchInput
        :model-value="searchInput"
        label="Search tasks"
        placeholder="Search title or description"
        @update:model-value="onSearchInput"
        @search="onSearchInput"
        @clear="onSearchClear"
      />

      <div class="mt-4 flex flex-wrap items-end gap-x-6 gap-y-3">
        <fieldset class="min-w-0">
          <legend class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            Status
          </legend>
          <div class="mt-1.5 flex flex-wrap gap-1.5" data-testid="status-filter">
            <FilterPill
              v-for="status in TASK_STATUSES"
              :key="status"
              :active="query.statuses.includes(status)"
              :data-status="status"
              @click="toggleStatus(status)"
            >
              {{ TASK_STATUS_LABELS[status] }}
            </FilterPill>
          </div>
        </fieldset>

        <fieldset class="min-w-0">
          <legend class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            Priority
          </legend>
          <div class="mt-1.5 flex flex-wrap gap-1.5" data-testid="priority-filter">
            <FilterPill
              v-for="priority in TASK_PRIORITIES"
              :key="priority"
              :active="query.priorities.includes(priority)"
              :data-priority="priority"
              @click="togglePriority(priority)"
            >
              {{ TASK_PRIORITY_LABELS[priority] }}
            </FilterPill>
          </div>
        </fieldset>

        <div class="flex flex-wrap items-center gap-2">
          <SelectPill
            :model-value="query.categoryId ?? ''"
            :options="categoryOptions"
            label="Category"
            placeholder="All categories"
            data-testid="category-filter"
            @update:model-value="onCategoryChange"
          />
          <SelectPill
            :model-value="query.sortBy"
            :options="sortOptions"
            label="Sort by"
            data-testid="sort-by"
            @update:model-value="onSortByChange"
          />
          <SelectPill
            :model-value="query.sortDir"
            :options="directionOptions"
            label="Sort direction"
            data-testid="sort-dir"
            @update:model-value="onSortDirChange"
          />
        </div>

        <label class="flex items-center gap-2 text-[13px] font-semibold text-ink">
          <ToggleSwitch
            :model-value="query.overdueOnly"
            label="Overdue only"
            data-testid="overdue-filter"
            @update:model-value="onOverdueChange"
          />
          Overdue only
        </label>
      </div>

      <div v-if="filtered" class="mt-4">
        <BaseButton
          variant="ghost"
          size="sm"
          data-testid="clear-filters"
          @click="clearFilters"
        >
          Clear filters
        </BaseButton>
      </div>
    </div>

    <p
      class="mt-4 text-sm text-muted"
      role="status"
      aria-live="polite"
      :aria-busy="loading || searchDebouncing ? 'true' : 'false'"
      data-testid="list-status"
    >
      {{ statusSummary }}
    </p>

    <ul
      v-if="loading && items.length === 0"
      class="mt-2 space-y-2"
      aria-hidden="true"
      data-testid="list-skeleton"
    >
      <li
        v-for="index in 4"
        :key="index"
        class="animate-pulse rounded-lg border border-line bg-surface p-4"
        data-testid="skeleton-row"
      >
        <div class="flex items-center gap-3">
          <span class="h-6 w-6 shrink-0 rounded-pill bg-surface-2" />
          <div class="min-w-0 flex-1 space-y-2">
            <span class="block h-3.5 w-1/3 rounded-pill bg-surface-2" />
            <span class="block h-3 w-2/3 rounded-pill bg-surface-2" />
          </div>
          <span class="h-8 w-24 rounded-pill bg-surface-2" />
        </div>
      </li>
    </ul>

    <div
      v-else-if="error"
      class="mt-2 rounded-xl border border-danger bg-danger-soft p-4"
      role="alert"
      data-testid="list-error"
    >
      <p class="text-sm text-danger">{{ error.message }}</p>
      <BaseButton variant="secondary" size="sm" class="mt-2" data-testid="list-retry" @click="retry">
        Retry
      </BaseButton>
    </div>

    <template v-else-if="loaded && items.length === 0">
      <EmptyState
        v-if="filtered"
        title="No tasks match these filters"
        description="Try fewer filters or search for something else."
        data-testid="list-empty"
      >
        <BaseButton variant="secondary" size="sm" data-testid="empty-clear-filters" @click="clearFilters">
          Clear filters
        </BaseButton>
      </EmptyState>
      <EmptyState
        v-else
        title="No tasks yet"
        description="Create the first task to start your list."
        data-testid="list-empty"
      >
        <BaseButton size="sm" to="/tasks/new">Create the first task</BaseButton>
      </EmptyState>
    </template>

    <ul v-else-if="items.length > 0" class="mt-2 space-y-2" data-testid="task-list">
      <TaskRow
        v-for="task in items"
        :key="task.id"
        :task="task"
        :busy="isRowBusy(task.id)"
        @change-status="onChangeStatus"
        @delete="onDelete"
      />
    </ul>

    <nav
      v-if="totalCount > 0"
      class="mt-5 flex flex-wrap items-center justify-between gap-2"
      aria-label="Task pagination"
    >
      <p class="text-[13px] font-medium text-muted" data-testid="page-range">
        {{ rangeStart }}–{{ rangeEnd }} of {{ totalCount }}
      </p>
      <div class="flex items-center gap-2">
        <IconButton label="Previous page" size="sm" :disabled="page <= 1" data-testid="page-prev" @click="goToPage(page - 1)">
          <ChevronLeft :size="16" aria-hidden="true" />
        </IconButton>
        <span class="text-[13px] font-semibold text-ink" data-testid="page-label">
          Page {{ page }} of {{ totalPages }}
        </span>
        <IconButton label="Next page" size="sm" :disabled="page >= totalPages" data-testid="page-next" @click="goToPage(page + 1)">
          <ChevronRight :size="16" aria-hidden="true" />
        </IconButton>
      </div>
    </nav>

    <TaskFormModal />
  </section>
</template>
