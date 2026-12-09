<script setup lang="ts">
/**
 * One plan suggestion (design-tracking.md 3 R-02, images 2 and 3; R-02b):
 *
 * - while it is open: the kind line in the accent colour ("Set priority → High"), the task
 *   title (a link to /tasks/{id}/edit when the task is known, B-009), the reason, and Approve
 *   (primary) / Reject (secondary), both disabled while the decision runs;
 * - once it is decided (in this session or already decided when the plan was loaded), it
 *   collapses into one banner line: "✓ Applied: <kind line> · <task title>" (success-soft),
 *   "Not applied: <code>" (danger-soft), "Rejected" or "Superseded by a newer plan" (muted).
 *   Nothing is shown as applied before the server response says so.
 *
 * Every text is data: interpolated only.
 */
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import BaseButton from '../../ui/BaseButton.vue'
import { TASK_PRIORITY_LABELS, type TaskPriority } from '../../services/tasksApi'
import type { PlanSuggestionResponse } from '../../services/dashboardApi'
import type { SuggestionOutcome } from '../../stores/dashboard'
import { suggestionBanner, type SuggestionBanner } from '../../dashboard/dashboardFacts'

const props = defineProps<{
  suggestion: PlanSuggestionResponse
  outcome: SuggestionOutcome | undefined
}>()

defineEmits<{ approve: [id: string]; reject: [id: string] }>()

/** The kind line: the arrow form of the reference ("Set priority → High"). */
const kindText = computed(() => {
  const suggestion = props.suggestion
  switch (suggestion.kind) {
    case 'setPriority': {
      const label = TASK_PRIORITY_LABELS[suggestion.value.toLowerCase() as TaskPriority]
      return `Set priority → ${label ?? suggestion.value}`
    }
    case 'setDueDate':
      return `Set due date → ${suggestion.value}`
    case 'setStatus':
      return suggestion.value === 'InProgress'
        ? 'Start the task → In progress'
        : `Set status → ${suggestion.value}`
    default:
      return suggestion.kind
  }
})

const busy = computed(() => props.outcome?.busy === true)

/** The task's edit page, or null when the suggestion carries no task id (B-009). */
const taskLink = computed(() =>
  props.suggestion.taskId ? `/tasks/${props.suggestion.taskId}/edit` : null,
)

/** The statuses the server stores for a suggestion that needs nothing more. */
const DECIDED_STATUSES: PlanSuggestionResponse['status'][] = [
  'applied',
  'failed',
  'rejected',
  'superseded',
]

/** True when the suggestion is decided: a stored decided status, or a server answer now. */
const decided = computed(
  () =>
    !busy.value &&
    (props.outcome?.response != null || DECIDED_STATUSES.includes(props.suggestion.status)),
)

/** The one-line outcome banner (null while nothing was decided). */
const banner = computed<SuggestionBanner | null>(() => {
  const outcome = props.outcome
  if (outcome?.busy) {
    return null
  }
  const fromStatus = suggestionBanner(props.suggestion, kindText.value, outcome?.response ?? null)
  if (fromStatus) {
    return fromStatus
  }
  if (outcome?.error?.status === 409) {
    return { text: 'Already decided: the plan was reloaded.', tone: 'muted', kind: 'already-decided' }
  }
  if (outcome?.error) {
    return { text: outcome.error.message, tone: 'danger', kind: 'error' }
  }
  return null
})

const showButtons = computed(
  () => props.suggestion.status === 'proposed' && !props.outcome?.response,
)

const TONES: Record<SuggestionBanner['tone'], string> = {
  success: 'bg-success-soft text-success',
  danger: 'bg-danger-soft text-danger',
  muted: 'bg-surface-2 text-muted',
}
</script>

<template>
  <!-- Decided: the one-line banner, never a full card with "Status: applied". -->
  <li
    v-if="decided && banner"
    class="rounded-md px-2 py-1 text-xs font-semibold"
    :class="TONES[banner.tone]"
    role="status"
    :data-testid="`suggestion-${banner.kind}-${suggestion.id}`"
    :data-kind="banner.kind"
  >
    {{ banner.text }}
  </li>

  <li
    v-else
    class="rounded-lg border border-line bg-surface p-4"
    :data-testid="`suggestion-${suggestion.id}`"
  >
    <p class="text-[13px] font-bold text-primary" :data-testid="`suggestion-kind-${suggestion.id}`">
      {{ kindText }}
    </p>
    <RouterLink
      v-if="taskLink"
      :to="taskLink"
      class="mt-1 block min-w-0 break-words text-[15px] font-semibold text-ink underline-offset-2 hover:underline focus-visible:underline focus-visible:outline-none"
      :data-testid="`suggestion-task-${suggestion.id}`"
    >
      {{ suggestion.taskTitle }}
    </RouterLink>
    <p
      v-else
      class="mt-1 min-w-0 break-words text-[15px] font-semibold text-ink"
      :data-testid="`suggestion-task-${suggestion.id}`"
    >
      {{ suggestion.taskTitle }}
    </p>
    <p
      class="mt-0.5 min-w-0 break-words text-xs text-muted"
      :data-testid="`suggestion-reason-${suggestion.id}`"
    >
      {{ suggestion.reason }}
    </p>

    <p
      v-if="banner"
      class="mt-2 rounded-md px-2 py-1 text-xs font-semibold"
      :class="TONES[banner.tone]"
      role="status"
      :data-testid="`suggestion-${banner.kind}-${suggestion.id}`"
      :data-kind="banner.kind"
    >
      {{ banner.text }}
    </p>

    <div v-if="showButtons" class="mt-3 flex flex-wrap gap-2">
      <BaseButton
        size="sm"
        :disabled="busy"
        :data-testid="`suggestion-approve-${suggestion.id}`"
        @click="$emit('approve', suggestion.id)"
      >
        Approve
      </BaseButton>
      <BaseButton
        variant="secondary"
        size="sm"
        :disabled="busy"
        :data-testid="`suggestion-reject-${suggestion.id}`"
        @click="$emit('reject', suggestion.id)"
      >
        Reject
      </BaseButton>
    </div>
  </li>
</template>
