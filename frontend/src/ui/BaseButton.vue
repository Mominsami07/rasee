<script setup lang="ts">
/**
 * The pill button of the kit (design-tracking.md 4.4): primary, secondary, ghost, danger,
 * success; sizes sm and md. Renders a <button>, or a RouterLink when `to` is given, so the
 * whole pill is one link.
 */
import { computed } from 'vue'
import { RouterLink } from 'vue-router'

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger' | 'success'
export type ButtonSize = 'sm' | 'md'

const props = withDefaults(
  defineProps<{
    variant?: ButtonVariant
    size?: ButtonSize
    type?: 'button' | 'submit' | 'reset'
    disabled?: boolean
    /** A route: the button becomes a RouterLink with the same look. */
    to?: string | null
    /** The native button id (label association, tests). */
    id?: string | null
  }>(),
  {
    variant: 'primary',
    size: 'md',
    type: 'button',
    disabled: false,
    to: null,
    id: null,
  },
)

const emit = defineEmits<{ click: [event: MouseEvent] }>()

const VARIANTS: Record<ButtonVariant, string> = {
  primary: 'bg-primary text-on-primary hover:bg-primary/94',
  secondary: 'bg-surface text-ink border border-line hover:bg-surface-2',
  ghost: 'bg-transparent text-ink hover:bg-surface-2',
  danger: 'bg-danger text-on-primary hover:bg-danger/94',
  success: 'bg-success text-on-primary hover:bg-success/94',
}

const SIZES: Record<ButtonSize, string> = {
  sm: 'h-[30px] px-3 text-[13px]',
  md: 'h-9 px-4 text-sm',
}

const classes = computed(() => [
  'inline-flex items-center justify-center gap-1.5 rounded-pill font-semibold',
  'transition-colors duration-150 ease-out',
  'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus',
  'disabled:pointer-events-none disabled:opacity-50',
  SIZES[props.size],
  VARIANTS[props.variant],
])

function onClick(event: MouseEvent): void {
  if (props.disabled) {
    event.preventDefault()
    return
  }
  emit('click', event)
}
</script>

<template>
  <RouterLink
    v-if="to"
    :to="to"
    :class="classes"
    :aria-disabled="disabled || undefined"
    :tabindex="disabled ? -1 : undefined"
    @click="onClick"
  >
    <slot />
  </RouterLink>
  <button
    v-else
    :id="id ?? undefined"
    :type="type"
    :class="classes"
    :disabled="disabled"
    @click="onClick"
  >
    <slot />
  </button>
</template>
