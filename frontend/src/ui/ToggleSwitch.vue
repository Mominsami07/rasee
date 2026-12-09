<script setup lang="ts">
/**
 * A switch (design-tracking.md 4.4): role="switch" with aria-checked, 36x20, the knob 16.
 * --line when off, --primary when on. Enter and Space toggle it (Space is handled by the
 * native button; Enter is added explicitly).
 */
import { computed } from 'vue'

const props = withDefaults(
  defineProps<{
    modelValue: boolean
    /** The accessible name, or use the label slot with an id. */
    label?: string | null
    labelledby?: string | null
    disabled?: boolean
  }>(),
  { label: null, labelledby: null, disabled: false },
)

const emit = defineEmits<{ 'update:modelValue': [value: boolean] }>()

const classes = computed(() => [
  'relative inline-flex h-5 w-9 shrink-0 items-center rounded-pill p-0.5',
  'transition-colors duration-150 ease-out',
  'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus',
  'disabled:pointer-events-none disabled:opacity-50',
  props.modelValue ? 'bg-primary' : 'bg-line',
])

function toggle(): void {
  if (!props.disabled) {
    emit('update:modelValue', !props.modelValue)
  }
}

function onKeydown(event: KeyboardEvent): void {
  if (event.key === 'Enter') {
    event.preventDefault()
    toggle()
  }
}
</script>

<template>
  <button
    type="button"
    role="switch"
    :class="classes"
    :aria-checked="modelValue ? 'true' : 'false'"
    :aria-label="label ?? undefined"
    :aria-labelledby="labelledby ?? undefined"
    :disabled="disabled"
    data-testid="toggle-switch"
    @click="toggle"
    @keydown="onKeydown"
  >
    <span
      class="block h-4 w-4 rounded-pill bg-surface transition-transform duration-150 ease-out"
      :class="modelValue ? 'translate-x-4' : 'translate-x-0'"
    />
  </button>
</template>
