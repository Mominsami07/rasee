<script setup lang="ts">
/**
 * The card of one recorded tool action (D-008: it comes from the action record, not from the
 * assistant's text). Design: design-tracking.md 3 R-05, image 6.
 *
 * - ToolCard (executed / approvedExecuted): a success-soft card with the "Done" pill, the tool
 *   name in mono, the main argument in muted text and the result line;
 * - ToolCard (failed / approvalFailed): danger-soft with the error messages;
 * - ApprovalCard (pendingApproval): a warning-soft card with a warning border, the "Waiting for
 *   your approval" pill and the tool name in mono. A task update shows a diff table of the
 *   fields that change (the current values from GET /api/tasks/{id}, fetched once); `remember`
 *   keeps its memory card; Approve (success) and Reject (secondary) decide it;
 * - rejected: the final state, no buttons.
 *
 * The outcome is honest: "Applied" is only shown when the server answered with a successful
 * action, and a failed decision shows the server's problem code.
 */
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import type { AssistantAction } from '../../services/assistantApi'
import { getTask } from '../../services/tasksApi'
import {
  actionBadge,
  actionErrorMessages,
  actionResultMessage,
  argumentLines,
  calendarProposalId,
  isPendingAction,
  rememberCategory,
  rememberText,
  REMEMBER_TOOL,
  summarizeArguments,
} from '../../assistant/actionView'
import { approvalDiffRows, diffableTaskId } from '../../assistant/approvalDiff'
import { useCategoriesStore } from '../../stores/categories'

const props = defineProps<{
  action: AssistantAction
  /** True while an approve or reject of this action runs. */
  busy?: boolean
  /** A transport error of the decision (the action's own errors come from its record). */
  decisionErrors?: string[]
  /** The problem code of a failed decision ("tool_execution_failed", "HTTP 500"). */
  decisionErrorCode?: string | null
  /** A note, e.g. that a 409 showed the action was already decided. */
  notice?: string | null
}>()

const emit = defineEmits<{ approve: [id: string]; reject: [id: string] }>()

const badge = computed(() => actionBadge(props.action))
const pending = computed(() => isPendingAction(props.action))
const summary = computed(() => summarizeArguments(props.action))
const lines = computed(() => argumentLines(props.action))
const errors = computed(() => [...actionErrorMessages(props.action), ...(props.decisionErrors ?? [])])
const resultMessage = computed(() => actionResultMessage(props.action))
const proposalId = computed(() => calendarProposalId(props.action))
/** `remember` gets its own card (the note and its category), not the argument table. */
const remember = computed(() => props.action.toolName === REMEMBER_TOOL)
const memoryCategory = computed(() => rememberCategory(props.action))
const memoryText = computed(() => rememberText(props.action))

/** The server said the approved action ran: the only case that may say "Applied". */
const applied = computed(() => props.action.status === 'approvedExecuted')

// --- The diff of a pending task update -------------------------------------
const diffTaskId = computed(() => diffableTaskId(props.action))
const diffTask = ref<Record<string, unknown> | null>(null)
const diffLoaded = ref(false)
const diffFailed = ref(false)
let diffRequested = false

/** The category names of the diff (the store is loaded once, when a task update needs it). */
const categories = useCategoriesStore()

/** The rows: old -> new when the task is known, the new values only while it is not. */
const diffRows = computed(() =>
  approvalDiffRows(props.action, diffLoaded.value && !diffFailed.value ? diffTask.value : null, {
    categoryName: (id: string) => categories.byId(id)?.name ?? null,
  }),
)

onMounted(() => {
  const id = diffTaskId.value
  if (!id || diffRequested) {
    return
  }
  diffRequested = true
  if (!categories.loaded && !categories.loading) {
    void categories.load()
  }
  getTask(id)
    .then((task) => {
      diffTask.value = { ...(task as unknown as Record<string, unknown>) }
    })
    .catch(() => {
      // 404 or any failure: the new values stay, with a note that the old ones are unknown.
      diffFailed.value = true
    })
    .finally(() => {
      diffLoaded.value = true
    })
})

const toneClasses: Record<string, string> = {
  success: 'border-success bg-success-soft',
  failure: 'border-danger bg-danger-soft',
  pending: 'border-warning bg-warning-soft',
  neutral: 'border-line bg-surface-2',
}

const badgeClasses: Record<string, string> = {
  success: 'bg-success text-on-primary',
  failure: 'bg-danger text-on-primary',
  pending: 'bg-warning text-on-primary',
  neutral: 'bg-muted text-surface',
}
</script>

<template>
  <li
    class="min-w-0 rounded-xl border p-3 text-sm"
    :class="toneClasses[badge.tone]"
    :data-testid="`action-card-${action.id}`"
    :data-status="action.status"
  >
    <div class="flex flex-wrap items-center gap-2">
      <span
        class="rounded-pill px-2.5 py-0.5 text-xs font-semibold"
        :class="badgeClasses[badge.tone]"
        data-testid="action-badge"
      >
        {{ badge.label }}
      </span>
      <span class="font-mono text-xs font-semibold break-all text-ink" data-testid="action-tool">{{
        action.toolName
      }}</span>
      <span
        v-if="summary && !pending && !remember"
        class="min-w-0 truncate text-muted"
        data-testid="action-summary"
        >{{ summary }}</span
      >
      <span
        v-if="applied"
        class="rounded-pill bg-success px-2.5 py-0.5 text-xs font-semibold text-on-primary"
        data-testid="action-applied"
      >
        Applied
      </span>
    </div>

    <div v-if="remember" class="mt-2" data-testid="remember-card">
      <p class="font-medium text-ink">Save to memory</p>
      <p v-if="memoryCategory" class="text-ink" data-testid="remember-category">
        Category: {{ memoryCategory }}
      </p>
      <blockquote
        v-if="memoryText"
        class="mt-1 border-l-4 border-line pl-3 text-ink italic break-words"
        data-testid="remember-text"
      >
        {{ memoryText }}
      </blockquote>
    </div>

    <template v-if="pending">
      <table
        v-if="diffTaskId && diffRows.length > 0"
        class="mt-2 w-full text-left text-xs"
        data-testid="approval-diff"
      >
        <caption class="sr-only">
          The fields this approval changes
        </caption>
        <tbody>
          <tr v-for="row in diffRows" :key="row.field" data-testid="diff-row" :data-field="row.field">
            <th scope="row" class="w-24 pr-2 font-mono font-medium text-muted">{{ row.field }}</th>
            <td class="min-w-0 break-words py-0.5">
              <template v-if="row.oldValue !== null">
                <span class="text-muted line-through" data-testid="diff-old">{{ row.oldValue }}</span>
                <span class="mx-1 text-muted" aria-hidden="true">→</span>
              </template>
              <span class="font-semibold text-warning" data-testid="diff-new">{{ row.newValue }}</span>
            </td>
          </tr>
        </tbody>
      </table>

      <p
        v-if="diffTaskId && diffLoaded && diffFailed"
        class="mt-1 text-xs text-muted"
        data-testid="diff-unavailable"
      >
        Current values unavailable
      </p>
      <p
        v-else-if="diffTaskId && !diffLoaded"
        class="mt-1 text-xs text-muted"
        data-testid="diff-loading"
      >
        Loading current values…
      </p>

      <dl
        v-if="!remember && !diffTaskId && lines.length > 0"
        class="mt-2 grid grid-cols-1 gap-x-3 gap-y-1 sm:grid-cols-[auto_1fr]"
      >
        <template v-for="line in lines" :key="line.key">
          <dt class="font-medium text-muted">{{ line.key }}</dt>
          <dd class="min-w-0 break-words">{{ line.value }}</dd>
        </template>
      </dl>
      <p v-if="action.description" class="mt-2 text-ink">{{ action.description }}</p>

      <div class="mt-3 flex flex-wrap items-center gap-2">
        <button
          type="button"
          class="inline-flex h-8 items-center justify-center rounded-pill bg-success px-3.5 text-[13px] font-semibold text-on-primary transition-colors duration-150 ease-out hover:bg-success/94 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:pointer-events-none disabled:opacity-50"
          :disabled="busy"
          :aria-busy="busy ? 'true' : 'false'"
          :aria-label="`Approve ${action.toolName}`"
          data-testid="action-approve"
          @click="emit('approve', action.id)"
        >
          Approve
        </button>
        <button
          type="button"
          class="inline-flex h-8 items-center justify-center rounded-pill border border-line bg-surface px-3.5 text-[13px] font-semibold text-ink transition-colors duration-150 ease-out hover:bg-surface-2 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:pointer-events-none disabled:opacity-50"
          :disabled="busy"
          :aria-busy="busy ? 'true' : 'false'"
          :aria-label="`Reject ${action.toolName}`"
          data-testid="action-reject"
          @click="emit('reject', action.id)"
        >
          Reject
        </button>
        <span v-if="busy" class="self-center text-muted" data-testid="action-deciding"
          >Sending your decision…</span
        >
      </div>
    </template>

    <p v-else-if="resultMessage" class="mt-1 text-ink" data-testid="action-result">
      {{ resultMessage }}
    </p>

    <p
      v-if="!applied && decisionErrorCode"
      class="mt-1 text-xs font-semibold text-danger"
      data-testid="action-not-applied"
    >
      Not applied: <span class="font-mono">{{ decisionErrorCode }}</span>
    </p>

    <p v-if="proposalId" class="mt-1 text-sm">
      <RouterLink
        :to="{ name: 'calendar-proposal', params: { id: proposalId } }"
        class="text-info underline underline-offset-2"
        data-testid="action-review-in-calendar"
      >
        Review in Calendar
      </RouterLink>
    </p>

    <ul v-if="errors.length > 0" class="mt-1 list-inside list-disc text-danger" data-testid="action-errors">
      <li v-for="(message, index) in errors" :key="`${message}-${index}`">{{ message }}</li>
    </ul>

    <p v-if="notice" class="mt-2 font-medium text-ink" data-testid="action-notice">
      {{ notice }}
    </p>
  </li>
</template>
