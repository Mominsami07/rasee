<script setup lang="ts">
/**
 * "Assumptions the AI made (N)" (design-tracking.md 3 R-02, image 1; D-014 label kept).
 *
 * The Disclosure is collapsed by default and keyboard accessible (its button toggles with
 * Enter and Space). The dropped-items note follows when the parser dropped something, and the
 * model and generation time sit in small text.
 *
 * The assumption text is AI output: data, interpolated only.
 */
import { computed } from 'vue'
import Disclosure from '../../ui/Disclosure.vue'

const props = defineProps<{
  assumptions: string[]
  droppedCount: number
  model: string
  generatedText: string
  timeZone: string
}>()

const summary = computed(() => `Assumptions the AI made (${props.assumptions.length})`)
</script>

<template>
  <div class="mt-4" data-testid="plan-assumptions">
    <Disclosure :summary="summary">
      <ul v-if="assumptions.length > 0" class="list-inside list-disc space-y-1">
        <li
          v-for="(assumption, index) in assumptions"
          :key="index"
          class="min-w-0 break-words"
          :data-testid="`assumption-${index}`"
        >
          {{ assumption }}
        </li>
      </ul>
      <p v-else class="text-muted">No assumptions were recorded.</p>

      <p v-if="droppedCount > 0" class="mt-2 font-medium text-warning" data-testid="dropped-note">
        {{ droppedCount }} suggested items were ignored because they did not match your data.
      </p>
    </Disclosure>

    <p class="mt-1 text-xs text-muted" data-testid="plan-meta">
      Model: <span class="font-mono">{{ model }}</span> · Generated {{ generatedText }}
      ({{ timeZone }})
    </p>
  </div>
</template>
