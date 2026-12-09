<script setup lang="ts">
/**
 * "Needs your approval" (design-tracking.md 3 R-02, images 2 and 3; R-02b): the plan's open
 * suggestions, one SuggestionCard each, with the count line. Suggestions already decided
 * (applied, rejected, failed, superseded: decided in this session or loaded as decided) are
 * not counted and not shown as cards: they go in a compact "Decided today" list of banners.
 *
 * The panel never decides anything itself: the outcomes come from the dashboard store, which
 * only repeats what the server answered (an applied change is applied because the response
 * says so).
 */
import { computed } from 'vue'
import { Check } from 'lucide-vue-next'
import SuggestionCard from './SuggestionCard.vue'
import type { PlanSuggestionResponse } from '../../services/dashboardApi'
import type { SuggestionOutcome } from '../../stores/dashboard'

const props = defineProps<{
  suggestions: PlanSuggestionResponse[]
  outcomes: Record<string, SuggestionOutcome>
  deciding: boolean
}>()

defineEmits<{ approve: [id: string]; reject: [id: string] }>()

/** The statuses the server stores for a suggestion that needs nothing more. */
const DECIDED_STATUSES: PlanSuggestionResponse['status'][] = [
  'applied',
  'failed',
  'rejected',
  'superseded',
]

function isDecided(suggestion: PlanSuggestionResponse): boolean {
  const outcome = props.outcomes[suggestion.id]
  if (outcome?.busy) {
    return false
  }
  return outcome?.response != null || DECIDED_STATUSES.includes(suggestion.status)
}

/** The suggestions still waiting for a decision, shown as cards. */
const waiting = computed(() => props.suggestions.filter((suggestion) => !isDecided(suggestion)))

/** The decided ones, shown as one-line banners under the cards. */
const decided = computed(() => props.suggestions.filter((suggestion) => isDecided(suggestion)))

const countLine = computed(() => {
  const count = waiting.value.length
  return count === 1 ? '1 change awaits approval' : `${count} changes await approval`
})
</script>

<template>
  <section aria-labelledby="approval-heading" data-testid="approval-panel">
    <div
      class="rounded-xl border border-line bg-surface-accent p-6 shadow-card"
      data-testid="approval-card"
    >
      <div class="flex items-center gap-2">
        <h2
          id="approval-heading"
          class="font-display text-lg font-bold tracking-[-0.01em] text-ink"
          data-testid="approval-heading"
        >
          Needs your approval
        </h2>
        <span
          v-if="waiting.length > 0"
          class="inline-flex h-6 min-w-6 items-center justify-center rounded-pill bg-warning-soft px-2 text-xs font-bold text-warning"
          :aria-label="`${waiting.length} waiting`"
          data-testid="approval-count"
        >
          {{ waiting.length }}
        </span>
      </div>
      <p class="mt-0.5 text-xs font-medium text-muted" data-testid="approval-count-line">
        {{ countLine }}
      </p>

      <ul v-if="waiting.length > 0" class="mt-3 space-y-3" data-testid="approval-open-list">
        <SuggestionCard
          v-for="suggestion in waiting"
          :key="suggestion.id"
          :suggestion="suggestion"
          :outcome="outcomes[suggestion.id]"
          @approve="$emit('approve', $event)"
          @reject="$emit('reject', $event)"
        />
      </ul>

      <p
        v-else
        class="mt-3 flex items-center gap-2 rounded-lg border border-dashed border-line px-3 py-4 text-sm text-muted"
        data-testid="approval-empty"
      >
        <Check :size="16" aria-hidden="true" />
        Nothing needs your approval.
      </p>

      <div v-if="decided.length > 0" class="mt-3" data-testid="approval-decided">
        <h3 class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">Decided today</h3>
        <ul class="mt-1 space-y-1" data-testid="approval-decided-list">
          <SuggestionCard
            v-for="suggestion in decided"
            :key="suggestion.id"
            :suggestion="suggestion"
            :outcome="outcomes[suggestion.id]"
          />
        </ul>
      </div>
    </div>
  </section>
</template>
