<script setup lang="ts">
/**
 * A collapsible section (design-tracking.md 2: "Assumptions the AI made (N)"): a button with
 * aria-expanded that opens its content, collapsed by default.
 */
import { ref, useId, watch } from 'vue'
import { ChevronDown } from 'lucide-vue-next'

const props = withDefaults(
  defineProps<{
    summary: string
    defaultOpen?: boolean
    /** Controlled mode: the open state comes from the parent. */
    open?: boolean | null
  }>(),
  { defaultOpen: false, open: null },
)

const internal = ref(props.defaultOpen || props.open === true)
const contentId = useId()
const buttonId = useId()

watch(
  () => props.open,
  (next) => {
    if (next !== null) {
      internal.value = next
    }
  },
)
</script>

<template>
  <div class="rounded-lg border border-line bg-surface" data-testid="disclosure">
    <button
      :id="buttonId"
      type="button"
      class="flex w-full items-center justify-between gap-2 px-4 py-3 text-left text-sm font-semibold text-ink transition-colors duration-150 ease-out hover:bg-surface-2 focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-focus"
      :aria-expanded="internal ? 'true' : 'false'"
      :aria-controls="contentId"
      data-testid="disclosure-button"
      @click="internal = !internal"
    >
      <slot name="summary">{{ summary }}</slot>
      <ChevronDown
        :size="16"
        aria-hidden="true"
        class="shrink-0 text-muted transition-transform duration-200"
        :class="internal ? 'rotate-180' : ''"
      />
    </button>
    <div
      v-show="internal"
      :id="contentId"
      role="region"
      :aria-labelledby="buttonId"
      class="border-t border-line px-4 py-3 text-sm text-ink"
      data-testid="disclosure-content"
    >
      <slot />
    </div>
  </div>
</template>
