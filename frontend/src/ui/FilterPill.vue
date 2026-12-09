<script setup lang="ts">
/**
 * A toggle filter pill (design-tracking.md 4.4): 32 high, surface-2 when off and
 * primary-soft + primary text when on. aria-pressed carries the state.
 */
import { computed } from 'vue'

const props = withDefaults(
  defineProps<{
    active?: boolean
    disabled?: boolean
  }>(),
  { active: false, disabled: false },
)

defineEmits<{ click: [event: MouseEvent] }>()

const classes = computed(() => [
  'inline-flex h-8 items-center gap-1 rounded-pill px-3 text-[13px] font-semibold',
  'transition-colors duration-150 ease-out',
  'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus',
  'disabled:pointer-events-none disabled:opacity-50',
  props.active ? 'bg-primary-soft text-primary' : 'bg-surface-2 text-muted hover:text-ink',
])
</script>

<template>
  <button
    type="button"
    :class="classes"
    :aria-pressed="active ? 'true' : 'false'"
    :disabled="disabled"
    data-testid="filter-pill"
    @click="$emit('click', $event)"
  >
    <slot />
  </button>
</template>
