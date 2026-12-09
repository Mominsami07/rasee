<script setup lang="ts">
/**
 * A one-of-N segmented control (design-tracking.md 2: Day|Week, System/Periwinkle/Warm/Dark).
 *
 * It is a group of buttons with aria-pressed on each option: simple, and every option stays
 * reachable with Tab (no roving tabindex to get lost in). The active option is inverse-filled.
 */
import { computed } from 'vue'

export interface SegmentOption {
  value: string
  label: string
}

const props = withDefaults(
  defineProps<{
    options: SegmentOption[]
    modelValue: string
    /** The accessible name of the group. */
    label: string
    /** Inverse fill for the active option (the default) or a soft primary fill. */
    tone?: 'inverse' | 'soft'
    size?: 'sm' | 'md'
  }>(),
  { tone: 'inverse', size: 'md' },
)

const emit = defineEmits<{ 'update:modelValue': [value: string] }>()

const ACTIVE: Record<'inverse' | 'soft', string> = {
  inverse: 'bg-inverse text-on-inverse',
  soft: 'bg-primary-soft text-primary',
}

const classes = computed(() => [
  'inline-flex gap-1 rounded-pill bg-surface-2 p-1',
  props.size === 'sm' ? 'h-8' : 'h-9',
])

function select(value: string): void {
  if (value !== props.modelValue) {
    emit('update:modelValue', value)
  }
}
</script>

<template>
  <div role="group" :aria-label="label" :class="classes" data-testid="segmented-control">
    <button
      v-for="option in options"
      :key="option.value"
      type="button"
      class="rounded-pill px-3 text-[13px] font-semibold transition-colors duration-150 ease-out focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
      :class="option.value === modelValue ? ACTIVE[tone] : 'text-muted hover:text-ink'"
      :aria-pressed="option.value === modelValue ? 'true' : 'false'"
      :data-value="option.value"
      @click="select(option.value)"
    >
      {{ option.label }}
    </button>
  </div>
</template>
