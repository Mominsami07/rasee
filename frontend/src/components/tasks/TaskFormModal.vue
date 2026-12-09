<script setup lang="ts">
/**
 * The create/edit task modal (design-tracking.md 3 R-03): the kit Modal around TaskForm.
 *
 * The routes stay the source of truth: `/tasks/new` opens it empty, `/tasks/:id/edit` opens it
 * filled from `GET /api/tasks/{id}`. Closing (Esc, backdrop, Cancel) returns to the task list
 * with the same query string. A 400 shows every field error at once and focuses the first
 * invalid field; a 404 of the edited task shows "Task not found".
 */
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import Modal from '../../ui/Modal.vue'
import TaskForm from './TaskForm.vue'
import { useTasksStore } from '../../stores/tasks'
import { ApiError } from '../../services/http'
import type { FieldErrors } from '../../services/http'
import { getTask, type Task, type TaskInput } from '../../services/tasksApi'
import { useBackToTaskList } from '../../tasks/useBackToTaskList'

const route = useRoute()
const store = useTasksStore()
const backToList = useBackToTaskList()

const open = computed(() => route.name === 'task-new' || route.name === 'task-edit')
const editingId = computed(() => (route.name === 'task-edit' ? String(route.params.id ?? '') : null))
const heading = computed(() => (editingId.value ? 'Edit task' : 'New task'))

const task = ref<Task | null>(null)
const loading = ref(false)
const loadError = ref<ApiError | null>(null)
const saving = ref(false)
const fieldErrors = ref<FieldErrors>({})
const bodyErrors = ref<string[]>([])
const focusField = ref(0)

function reset(): void {
  task.value = null
  loading.value = false
  loadError.value = null
  saving.value = false
  fieldErrors.value = {}
  bodyErrors.value = []
}

async function loadTask(id: string): Promise<void> {
  loading.value = true
  loadError.value = null
  try {
    task.value = await getTask(id)
  } catch (caught) {
    loadError.value =
      caught instanceof ApiError
        ? caught
        : new ApiError('The task could not be loaded.', { status: 0 })
  } finally {
    loading.value = false
  }
}

watch(
  [open, editingId],
  ([isOpen, id]) => {
    reset()
    if (isOpen && id) {
      void loadTask(id)
    }
  },
  { immediate: true },
)

function close(): void {
  if (saving.value) {
    return
  }
  backToList()
}

async function onSubmit(input: TaskInput): Promise<void> {
  if (saving.value) {
    return
  }

  saving.value = true
  fieldErrors.value = {}
  bodyErrors.value = []

  try {
    if (editingId.value) {
      await store.update(editingId.value, input)
    } else {
      await store.create(input)
    }
    backToList()
  } catch (caught) {
    applySaveError(caught)
  } finally {
    saving.value = false
  }
}

function applySaveError(caught: unknown): void {
  if (caught instanceof ApiError && caught.isValidation) {
    const { body, ...fields } = caught.errors
    fieldErrors.value = fields
    bodyErrors.value = body ?? []
    if (Object.keys(fields).length === 0 && bodyErrors.value.length === 0) {
      bodyErrors.value = [caught.message]
    }
  } else {
    bodyErrors.value = [
      caught instanceof ApiError ? caught.message : 'The task could not be saved.',
    ]
  }
  focusField.value += 1
}
</script>

<template>
  <Modal :open="open" :title="heading" @close="close">
    <p v-if="loading" class="text-sm text-muted" role="status" data-testid="modal-loading">
      Loading the task…
    </p>

    <div
      v-else-if="loadError && loadError.isNotFound"
      class="rounded-md bg-surface-2 p-4"
      data-testid="task-not-found"
    >
      <p class="font-semibold text-ink">Task not found</p>
      <p class="mt-1 text-sm text-muted">
        No task with id <code class="break-all">{{ editingId }}</code> exists. It may have been
        deleted.
      </p>
      <button
        type="button"
        class="mt-2 text-sm font-semibold text-primary underline underline-offset-2"
        @click="close"
      >
        Back to the task list
      </button>
    </div>

    <div
      v-else-if="loadError"
      class="rounded-md bg-danger-soft p-3"
      role="alert"
      data-testid="task-load-error"
    >
      <p class="text-sm text-danger">{{ loadError.message }}</p>
      <button
        type="button"
        class="mt-2 text-sm font-semibold text-danger underline underline-offset-2"
        @click="editingId && loadTask(editingId)"
      >
        Retry
      </button>
    </div>

    <TaskForm
      v-else
      :key="task?.id ?? 'new'"
      data-testid="task-form"
      :task="task"
      :saving="saving"
      :field-errors="fieldErrors"
      :body-errors="bodyErrors"
      :focus-field="focusField"
      @submit="onSubmit"
    >
      <template #actions>
        <button
          type="button"
          class="h-9 rounded-pill border border-line bg-surface px-4 text-sm font-semibold text-ink transition-colors duration-150 ease-out hover:bg-surface-2 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
          data-testid="modal-cancel"
          @click="close"
        >
          Cancel
        </button>
      </template>
    </TaskForm>
  </Modal>
</template>
