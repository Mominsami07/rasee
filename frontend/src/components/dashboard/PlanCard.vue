<script setup lang="ts">
/**
 * "Plan for the day" (design-tracking.md 3 R-02; D-014 labels kept).
 *
 * - The title, the "AI suggestion" badge and the generate button ("Generate plan" when there
 *   is none yet, "Generate a new plan" after one). The button is disabled while generating
 *   or while a suggestion decision is in flight, with a spinner while it runs.
 * - The 502/503 texts are the fixed ones from the API module, never a raw exception.
 * - The AI summary, then the PlanTimeline of the blocks, then the assumptions disclosure.
 * - Without a plan: an empty state with the generate button.
 *
 * The summary is AI output: interpolated only, labelled as a suggestion.
 */
import { computed } from 'vue'
import { RefreshCw, WandSparkles } from 'lucide-vue-next'
import BaseButton from '../../ui/BaseButton.vue'
import EmptyState from '../../ui/EmptyState.vue'
import Pill from '../../ui/Pill.vue'
import Spinner from '../../ui/Spinner.vue'
import PlanTimeline from './PlanTimeline.vue'
import AssumptionsDisclosure from './AssumptionsDisclosure.vue'
import { formatTime } from '../../calendar/calendarView'
import {
  AI_ANSWER_UNREADABLE,
  AI_UNAVAILABLE,
  type DailyPlanResponse,
} from '../../services/dashboardApi'
import type { ApiError } from '../../services/http'

const props = defineProps<{
  plan: DailyPlanResponse | null
  loading: boolean
  loadError: ApiError | null
  generating: boolean
  generateError: ApiError | null
  /** A suggestion decision is in flight: the generate button waits too. */
  deciding: boolean
  /** The instant "future" is measured from (a fixed one in tests). */
  now?: Date
}>()

defineEmits<{ generate: [] }>()

const planZone = computed(() => props.plan?.timeZone ?? 'UTC')

/** The time of the facts the plan was built from (the plan DTO has no own timestamp). */
const planGeneratedText = computed(() =>
  props.plan ? formatTime(props.plan.facts.generatedAt, planZone.value) : '',
)

/** The text of a failed plan request: the fixed 502/503 texts, or the server's own message. */
function planErrorText(error: ApiError | null): string | null {
  if (!error) {
    return null
  }
  if (error.status === 502) {
    return AI_ANSWER_UNREADABLE
  }
  if (error.status === 503) {
    return AI_UNAVAILABLE
  }
  return error.message
}

const generateLabel = computed(() => {
  if (props.generating) {
    return 'Generating…'
  }
  return props.plan ? 'Generate a new plan' : 'Generate plan'
})
</script>

<template>
  <section aria-labelledby="plan-heading" data-testid="plan-section">
    <div
      class="rounded-xl border border-line bg-surface p-6 shadow-card"
      data-testid="plan-card"
    >
      <div class="flex flex-wrap items-center gap-2">
        <h2
          id="plan-heading"
          class="font-display text-lg font-bold tracking-[-0.01em] text-ink"
        >
          Plan for the day
        </h2>
        <Pill tone="ai" data-testid="ai-suggestion-badge">
          <WandSparkles :size="12" aria-hidden="true" />
          AI suggestion
        </Pill>
        <BaseButton
          variant="secondary"
          size="sm"
          class="ml-auto"
          :disabled="generating || deciding"
          data-testid="generate-plan"
          @click="$emit('generate')"
        >
          <RefreshCw :size="14" aria-hidden="true" :class="generating ? 'animate-spin' : ''" />
          {{ generateLabel }}
        </BaseButton>
      </div>

      <p v-if="generating" class="mt-2" data-testid="plan-generating">
        <Spinner label="The AI is planning your day…" size="sm" />
      </p>

      <div
        v-if="generateError"
        class="mt-2 rounded-md border border-danger bg-danger-soft p-3 text-sm text-danger"
        role="alert"
        data-testid="plan-generate-error"
      >
        <p>{{ planErrorText(generateError) }}</p>
        <ul v-if="Object.keys(generateError.errors).length > 0" class="mt-1 list-inside list-disc">
          <li v-for="(messages, field) in generateError.errors" :key="field">
            {{ field }}: {{ messages.join(' ') }}
          </li>
        </ul>
      </div>

      <p v-if="loading && !plan" class="mt-2 text-sm text-muted" role="status" data-testid="plan-loading">
        Loading the last plan…
      </p>

      <div
        v-else-if="loadError"
        class="mt-2 rounded-md border border-danger bg-danger-soft p-3 text-sm text-danger"
        role="alert"
        data-testid="plan-load-error"
      >
        {{ loadError.message }}
      </div>

      <template v-if="plan">
        <p class="mt-2 text-sm text-muted" data-testid="replace-note">
          A new plan replaces the open suggestions of the previous one.
        </p>

        <p
          class="mt-3 min-w-0 whitespace-pre-wrap break-words text-sm text-ink"
          data-testid="plan-summary"
        >
          {{ plan.summary }}
        </p>

        <p class="mt-1 text-xs font-medium text-muted" data-testid="plan-block-count">
          {{ plan.blocks.length }} time block{{ plan.blocks.length === 1 ? '' : 's' }}
        </p>

        <div v-if="plan.blocks.length > 0" class="mt-3">
          <PlanTimeline
            :plan-id="plan.id"
            :blocks="plan.blocks"
            :sections="plan.facts.tasks.sections"
            :plan-date="plan.date"
            :time-zone="plan.timeZone"
            :now="now"
          />
        </div>

        <AssumptionsDisclosure
          :assumptions="plan.assumptions"
          :dropped-count="plan.droppedCount"
          :model="plan.model"
          :generated-text="planGeneratedText"
          :time-zone="planZone"
        />
      </template>

      <EmptyState
        v-else-if="!loading && !loadError && !generateError"
        class="mt-3"
        title="No plan for this day yet"
        description="The assistant can turn your tasks and free time into a plan; you approve every suggested change."
        data-testid="plan-empty"
      >
        <BaseButton
          :disabled="generating || deciding"
          data-testid="generate-plan-empty"
          @click="$emit('generate')"
        >
          Generate plan
        </BaseButton>
      </EmptyState>
    </div>
  </section>
</template>
