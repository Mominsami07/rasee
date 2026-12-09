<script setup lang="ts">
/**
 * The task form, shared by create and edit.
 *
 * The parent owns the request: it passes `saving`, the server `fieldErrors` and `bodyErrors`,
 * and the form emits `submit` with the edited values. After a failed save the focus moves to
 * the first invalid field (the `focusField` prop is the parent's signal).
 */
import { onMounted, ref, watch } from 'vue'
import { useCategoriesStore } from '../../stores/categories'
import {
  TASK_PRIORITIES,
  TASK_PRIORITY_LABELS,
  TASK_STATUSES,
  TASK_STATUS_LABELS,
  type Task,
  type TaskInput,
  type TaskPriority,
  type TaskStatus,
} from '../../services/tasksApi'
import type { FieldErrors } from '../../services/http'

const props = defineProps<{
  /** The task to edit, or null when creating. */
  task?: Task | null
  saving?: boolean
  fieldErrors?: FieldErrors
  /** Whole-body errors (`body`) and other non-field errors, shown at the top. */
  bodyErrors?: string[]
  /** Increment to move the focus to the first invalid field. */
  focusField?: number
}>()

const emit = defineEmits<{ submit: [input: TaskInput] }>()

const categories = useCategoriesStore()

const title = ref(props.task?.title ?? '')
const description = ref(props.task?.description ?? '')
const status = ref<TaskStatus>(props.task?.status ?? 'todo')
const priority = ref<TaskPriority>(props.task?.priority ?? 'medium')
const dueDate = ref(props.task?.dueDate ?? '')
const categoryId = ref(props.task?.categoryId ?? '')

// Template refs, one per field, so a failed save can move the focus to the first invalid one.
const titleInput = ref<HTMLInputElement | null>(null)
const descriptionInput = ref<HTMLTextAreaElement | null>(null)
const statusInput = ref<HTMLSelectElement | null>(null)
const priorityInput = ref<HTMLSelectElement | null>(null)
const dueDateInput = ref<HTMLInputElement | null>(null)
const categoryInput = ref<HTMLSelectElement | null>(null)
const bodyAlert = ref<HTMLDivElement | null>(null)

/** The order in which fields are shown, used to pick the first invalid one. */
const FIELD_ORDER = ['title', 'description', 'status', 'priority', 'dueDate', 'categoryId'] as const
type FieldName = (typeof FIELD_ORDER)[number]

const fieldElements: Record<FieldName, () => HTMLElement | null> = {
  title: () => titleInput.value,
  description: () => descriptionInput.value,
  status: () => statusInput.value,
  priority: () => priorityInput.value,
  dueDate: () => dueDateInput.value,
  categoryId: () => categoryInput.value,
}

function errorsFor(field: FieldName): string[] {
  return props.fieldErrors?.[field] ?? []
}

/** Id of the first error message of a field (the messages are `field-error-<field>-<index>`). */
function describedBy(field: FieldName): string | undefined {
  return errorsFor(field).length > 0 ? `field-error-${field}-0` : undefined
}

function invalid(field: FieldName): boolean {
  return errorsFor(field).length > 0
}

function focusFirstInvalid(): void {
  const first = FIELD_ORDER.find((field) => errorsFor(field).length > 0)
  if (first) {
    fieldElements[first]()?.focus()
    return
  }
  bodyAlert.value?.focus()
}

function onSubmit(): void {
  if (props.saving) {
    return
  }
  emit('submit', {
    title: title.value.trim(),
    description: description.value.trim() === '' ? null : description.value.trim(),
    status: status.value,
    priority: priority.value,
    dueDate: dueDate.value === '' ? null : dueDate.value,
    categoryId: categoryId.value === '' ? null : categoryId.value,
  })
}

watch(
  () => props.focusField,
  (value) => {
    if (value) {
      focusFirstInvalid()
    }
  },
)

onMounted(() => {
  if (!categories.loaded) {
    void categories.load()
  }
})
</script>

<template>
  <form class="mt-4 space-y-4" novalidate @submit.prevent="onSubmit">
    <div
      v-if="bodyErrors && bodyErrors.length > 0"
      ref="bodyAlert"
      tabindex="-1"
      class="rounded border border-danger bg-danger-soft p-3 text-sm text-danger"
      role="alert"
      data-testid="body-errors"
    >
      <p v-for="message in bodyErrors" :key="message">{{ message }}</p>
    </div>

    <div>
      <label for="task-title" class="text-sm font-medium">
        Title <span aria-hidden="true">*</span>
      </label>
      <input
        id="task-title"
        ref="titleInput"
        v-model="title"
        type="text"
        maxlength="200"
        required
        class="mt-1 w-full rounded border px-2 py-1.5 text-sm"
        :class="invalid('title') ? 'border-danger' : 'border-line'"
        :aria-invalid="invalid('title') ? 'true' : undefined"
        :aria-describedby="describedBy('title')"
        data-testid="field-title"
      />
      <p
        v-for="(message, index) in errorsFor('title')"
        :id="`field-error-title-${index}`"
        :key="message"
        class="mt-1 text-sm text-danger"
        data-testid="error-title"
      >
        {{ message }}
      </p>
    </div>

    <div>
      <label for="task-description" class="text-sm font-medium">Description</label>
      <textarea
        id="task-description"
        ref="descriptionInput"
        v-model="description"
        rows="3"
        maxlength="4000"
        class="mt-1 w-full rounded border px-2 py-1.5 text-sm"
        :class="invalid('description') ? 'border-danger' : 'border-line'"
        :aria-invalid="invalid('description') ? 'true' : undefined"
        :aria-describedby="describedBy('description')"
        data-testid="field-description"
      />
      <p
        v-for="(message, index) in errorsFor('description')"
        :id="`field-error-description-${index}`"
        :key="message"
        class="mt-1 text-sm text-danger"
        data-testid="error-description"
      >
        {{ message }}
      </p>
    </div>

    <div class="grid gap-4 sm:grid-cols-2">
      <div>
        <label for="task-status" class="text-sm font-medium">Status</label>
        <select
          id="task-status"
          ref="statusInput"
          v-model="status"
          class="mt-1 w-full rounded border px-2 py-1.5 text-sm"
          :class="invalid('status') ? 'border-danger' : 'border-line'"
          :aria-invalid="invalid('status') ? 'true' : undefined"
          :aria-describedby="describedBy('status')"
          data-testid="field-status"
        >
          <option v-for="value in TASK_STATUSES" :key="value" :value="value">
            {{ TASK_STATUS_LABELS[value] }}
          </option>
        </select>
        <p
          v-for="(message, index) in errorsFor('status')"
          :id="`field-error-status-${index}`"
          :key="message"
          class="mt-1 text-sm text-danger"
          data-testid="error-status"
        >
          {{ message }}
        </p>
      </div>

      <div>
        <label for="task-priority" class="text-sm font-medium">Priority</label>
        <select
          id="task-priority"
          ref="priorityInput"
          v-model="priority"
          class="mt-1 w-full rounded border px-2 py-1.5 text-sm"
          :class="invalid('priority') ? 'border-danger' : 'border-line'"
          :aria-invalid="invalid('priority') ? 'true' : undefined"
          :aria-describedby="describedBy('priority')"
          data-testid="field-priority"
        >
          <option v-for="value in TASK_PRIORITIES" :key="value" :value="value">
            {{ TASK_PRIORITY_LABELS[value] }}
          </option>
        </select>
        <p
          v-for="(message, index) in errorsFor('priority')"
          :id="`field-error-priority-${index}`"
          :key="message"
          class="mt-1 text-sm text-danger"
          data-testid="error-priority"
        >
          {{ message }}
        </p>
      </div>

      <div>
        <label for="task-due-date" class="text-sm font-medium">Due date</label>
        <input
          id="task-due-date"
          ref="dueDateInput"
          v-model="dueDate"
          type="date"
          class="mt-1 w-full rounded border px-2 py-1.5 text-sm"
          :class="invalid('dueDate') ? 'border-danger' : 'border-line'"
          :aria-invalid="invalid('dueDate') ? 'true' : undefined"
          :aria-describedby="describedBy('dueDate')"
          data-testid="field-due-date"
        />
        <p
          v-for="(message, index) in errorsFor('dueDate')"
          :id="`field-error-dueDate-${index}`"
          :key="message"
          class="mt-1 text-sm text-danger"
          data-testid="error-dueDate"
        >
          {{ message }}
        </p>
      </div>

      <div>
        <label for="task-category" class="text-sm font-medium">Category</label>
        <select
          id="task-category"
          ref="categoryInput"
          v-model="categoryId"
          class="mt-1 w-full rounded border px-2 py-1.5 text-sm"
          :class="invalid('categoryId') ? 'border-danger' : 'border-line'"
          :aria-invalid="invalid('categoryId') ? 'true' : undefined"
          :aria-describedby="describedBy('categoryId')"
          data-testid="field-category"
        >
          <option value="">No category</option>
          <option v-for="category in categories.items" :key="category.id" :value="category.id">
            {{ category.name }}
          </option>
        </select>
        <p
          v-for="(message, index) in errorsFor('categoryId')"
          :id="`field-error-categoryId-${index}`"
          :key="message"
          class="mt-1 text-sm text-danger"
          data-testid="error-categoryId"
        >
          {{ message }}
        </p>
      </div>
    </div>

    <div class="flex flex-wrap gap-2">
      <button
        type="submit"
        class="rounded bg-inverse px-4 py-1.5 text-sm font-medium text-on-inverse hover:opacity-90 disabled:opacity-50"
        :disabled="saving"
        data-testid="submit-button"
      >
        {{ saving ? 'Saving…' : task ? 'Save changes' : 'Create task' }}
      </button>
      <slot name="actions" />
    </div>
    <span class="sr-only" aria-live="polite">{{ saving ? 'Saving…' : '' }}</span>
  </form>
</template>
