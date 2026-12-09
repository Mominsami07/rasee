<script setup lang="ts">
/**
 * A square icon-only button (design-tracking.md 4.4). The accessible name is required:
 * every icon button must carry an aria-label (or the caller's own label).
 */
import { computed } from 'vue'

export type IconButtonSize = 'sm' | 'md'
export type IconButtonTone = 'neutral' | 'primary' | 'danger' | 'success'

const props = withDefaults(
  defineProps<{
    /** The accessible name. Required: an icon alone says nothing to a screen reader. */
    label: string
    size?: IconButtonSize
    tone?: IconButtonTone
    disabled?: boolean
    type?: 'button' | 'submit' | 'reset'
    /** The active (pressed) state of a toggle-like icon button. */
    active?: boolean
  }>(),
  {
    size: 'md',
    tone: 'neutral',
    disabled: false,
    type: 'button',
    active: false,
  },
)

defineEmits<{ click: [event: MouseEvent] }>()

const TONES: Record<IconButtonTone, string> = {
  neutral: 'text-muted hover:bg-surface-2 hover:text-ink',
  primary: 'text-primary hover:bg-primary-soft',
  danger: 'text-danger hover:bg-danger-soft',
  success: 'text-success hover:bg-success-soft',
}

const SIZES: Record<IconButtonSize, string> = {
  sm: 'h-7 w-7',
  md: 'h-9 w-9',
}

const classes = computed(() => [
  'inline-flex shrink-0 items-center justify-center rounded-md',
  'transition-colors duration-150 ease-out',
  'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus',
  'disabled:pointer-events-none disabled:opacity-50',
  SIZES[props.size],
  TONES[props.tone],
  props.active ? 'bg-primary-soft text-primary' : '',
])
</script>

<template>
  <button
    :type="type"
    :class="classes"
    :aria-label="label"
    :title="label"
    :aria-pressed="active ? 'true' : undefined"
    :disabled="disabled"
    @click="$emit('click', $event)"
  >
    <slot />
  </button>
</template>
