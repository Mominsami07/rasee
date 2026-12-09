<script setup lang="ts">
/**
 * One task of the list as a card (design-tracking.md 3 R-03, image 4):
 *
 * - the complete toggle: a circle; a done task shows a filled success check, its title is
 *   struck through and the row is muted. Un-checking a done task returns it to To do.
 * - the title, the description (one line, muted) and the badges: status, priority (a tone per
 *   priority), the due date and the relative Overdue (danger) / Today (warning) badge.
 * - on the right: the status select pill and the edit (pencil) / delete (trash) icon buttons.
 *   Delete asks for confirmation first (two-step, inline).
 *
 * The title and description are data: interpolated only.
 */
import { computed, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { Check, Pencil, Trash2 } from 'lucide-vue-next'
import {
  TASK_PRIORITY_LABELS,
  TASK_STATUSES,
  TASK_STATUS_LABELS,
  todayLocalIsoDate,
  type Task,
  type TaskPriority,
  type TaskStatus,
} from '../../services/tasksApi'
import { dueDateBadge, formatDueDate } from '../../tasks/taskDates'
import IconButton from '../../ui/IconButton.vue'
import Pill from '../../ui/Pill.vue'
import BaseButton from '../../ui/BaseButton.vue'
import type { PillTone } from '../../ui/Pill.vue'

const props = defineProps<{
  task: Task
  /** True while a status change or delete for this row is in flight. */
  busy?: boolean
}>()

const emit = defineEmits<{
  changeStatus: [id: string, status: TaskStatus]
  delete: [id: string]
}>()

const router = useRouter()

const confirmingDelete = ref(false)

/** The priority tone: low neutral, medium info, high warning, urgent danger. */
const PRIORITY_TONES: Record<TaskPriority, PillTone> = {
  low: 'muted',
  medium: 'info',
  high: 'warning',
  urgent: 'danger',
}

const STATUS_TONES: Record<TaskStatus, PillTone> = {
  todo: 'neutral',
  inProgress: 'success',
  done: 'success',
  cancelled: 'muted',
}

const done = computed(() => props.task.status === 'done')
const priorityTone = computed(() => PRIORITY_TONES[props.task.priority] ?? 'neutral')
const statusTone = computed(() => STATUS_TONES[props.task.status] ?? 'neutral')
const priorityLabel = computed(() => TASK_PRIORITY_LABELS[props.task.priority] ?? props.task.priority)
const statusLabel = computed(() => TASK_STATUS_LABELS[props.task.status] ?? props.task.status)

const today = todayLocalIsoDate()
const badge = computed(() => dueDateBadge(props.task, today))
const dueLabel = computed(() => formatDueDate(props.task.dueDate))

// A finished or failed row action closes the confirmation again.
watch(
  () => props.busy,
  (busy) => {
    if (busy) {
      confirmingDelete.value = false
    }
  },
)

/** The circle: done -> back to To do; anything else -> done. */
function onToggleComplete(): void {
  emit('changeStatus', props.task.id, done.value ? 'todo' : 'done')
}

function onStatusChange(event: Event): void {
  const value = (event.target as HTMLSelectElement).value as TaskStatus
  if (value !== props.task.status) {
    emit('changeStatus', props.task.id, value)
  }
}

function openEdit(): void {
  void router.push(`/tasks/${props.task.id}/edit`)
}

function confirmDelete(): void {
  emit('delete', props.task.id)
}
</script>

<template>
  <li
    class="rounded-lg border border-line bg-surface p-4 shadow-card transition-colors duration-150 ease-out"
    :class="done ? 'text-muted' : 'text-ink'"
    :data-testid="`task-row-${task.id}`"
  >
    <div class="flex flex-wrap items-start gap-3">
      <button
        type="button"
        class="mt-0.5 inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-pill border transition-colors duration-150 ease-out focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:pointer-events-none disabled:opacity-50"
        :class="
          done
            ? 'border-success bg-success text-on-primary'
            : 'border-line bg-surface text-transparent hover:border-success hover:text-success'
        "
        :aria-pressed="done ? 'true' : 'false'"
        :aria-label="done ? `Mark ${task.title} as not done` : `Mark ${task.title} as done`"
        :disabled="busy"
        data-testid="complete-toggle"
        @click="onToggleComplete"
      >
        <Check :size="14" aria-hidden="true" />
      </button>

      <div class="min-w-0 flex-1">
        <p
          class="min-w-0 break-words text-[15px] font-semibold leading-[22px]"
          :class="done ? 'text-muted line-through' : 'text-ink'"
          data-testid="task-title"
        >
          {{ task.title }}
        </p>
        <p
          v-if="task.description"
          class="mt-0.5 truncate text-sm text-muted"
          :title="task.description"
          data-testid="task-description"
        >
          {{ task.description }}
        </p>

        <div class="mt-2 flex flex-wrap items-center gap-1.5">
          <Pill :tone="statusTone" data-testid="task-status">{{ statusLabel }}</Pill>
          <Pill
            :tone="priorityTone"
            :data-testid="`task-priority-${task.priority}`"
            data-priority
          >
            {{ priorityLabel }}
          </Pill>
          <Pill v-if="dueLabel" tone="neutral" data-testid="task-due">
            <span class="font-mono">Due {{ dueLabel }}</span>
          </Pill>
          <Pill v-if="badge === 'overdue'" tone="danger" data-testid="badge-overdue">
            Overdue
          </Pill>
          <Pill v-else-if="badge === 'today'" tone="warning" data-testid="badge-today">
            Today
          </Pill>
          <Pill v-if="task.categoryName" tone="muted" data-testid="task-category">
            {{ task.categoryName }}
          </Pill>
        </div>
      </div>

      <div class="flex shrink-0 items-center gap-1.5">
        <label class="sr-only" :for="`row-status-${task.id}`">
          Change status of {{ task.title }}
        </label>
        <select
          :id="`row-status-${task.id}`"
          class="h-8 appearance-none rounded-pill bg-surface-2 px-3 text-[13px] font-semibold text-ink transition-colors duration-150 ease-out hover:bg-line/60 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:pointer-events-none disabled:opacity-50"
          :value="task.status"
          :disabled="busy"
          data-testid="status-select"
          @change="onStatusChange"
        >
          <option v-for="status in TASK_STATUSES" :key="status" :value="status">
            {{ TASK_STATUS_LABELS[status] }}
          </option>
        </select>

        <IconButton
          label="Edit"
          :aria-label="`Edit ${task.title}`"
          :disabled="busy"
          data-testid="edit-button"
          @click="openEdit"
        >
          <Pencil :size="16" aria-hidden="true" />
        </IconButton>
        <IconButton
          label="Delete"
          :aria-label="`Delete ${task.title}`"
          tone="danger"
          :disabled="busy"
          data-testid="delete-button"
          @click="confirmingDelete = true"
        >
          <Trash2 :size="16" aria-hidden="true" />
        </IconButton>
      </div>
    </div>

    <div
      v-if="confirmingDelete"
      class="mt-3 flex flex-wrap items-center gap-2 rounded-md bg-danger-soft px-3 py-2"
      data-testid="delete-confirmation"
    >
      <span class="text-sm font-medium text-danger">Delete “{{ task.title }}”?</span>
      <BaseButton
        size="sm"
        variant="danger"
        :disabled="busy"
        data-testid="delete-confirm"
        @click="confirmDelete"
      >
        Yes, delete
      </BaseButton>
      <BaseButton size="sm" variant="secondary" data-testid="delete-cancel" @click="confirmingDelete = false">
        Cancel
      </BaseButton>
    </div>

    <span class="sr-only" aria-live="polite">
      {{ busy ? `Updating ${task.title}…` : '' }}
    </span>
  </li>
</template>
