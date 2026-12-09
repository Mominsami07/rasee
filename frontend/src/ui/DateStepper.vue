<script setup lang="ts">
/**
 * The date stepper `‹ Today ›` (design-tracking.md 2 and 4.5): the previous and next buttons
 * emit `previous`/`next`, the middle button emits `today`. `date` is the label text.
 */
import { ChevronLeft, ChevronRight } from 'lucide-vue-next'
import IconButton from './IconButton.vue'

withDefaults(
  defineProps<{
    /** The shown date's text, e.g. "Wed, 9 Dec 2026". */
    date: string
    label?: string
    disabled?: boolean
  }>(),
  { label: 'Today', disabled: false },
)

defineEmits<{ previous: []; next: []; today: [] }>()
</script>

<template>
  <div class="inline-flex items-center gap-1" data-testid="date-stepper">
    <IconButton label="Previous day" size="sm" :disabled="disabled" @click="$emit('previous')">
      <ChevronLeft :size="16" aria-hidden="true" />
    </IconButton>
    <button
      type="button"
      class="h-7 rounded-pill px-3 font-mono text-[13px] font-semibold text-ink transition-colors duration-150 ease-out hover:bg-surface-2 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
      :disabled="disabled"
      data-testid="date-stepper-today"
      @click="$emit('today')"
    >
      <span class="sr-only">{{ label }}: </span>{{ date }}
    </button>
    <IconButton label="Next day" size="sm" :disabled="disabled" @click="$emit('next')">
      <ChevronRight :size="16" aria-hidden="true" />
    </IconButton>
  </div>
</template>
