<script setup lang="ts">
/**
 * A small badge/pill (design-tracking.md 4.4): 24 high, tinted `*-soft` background with the
 * toned text. Tones: neutral, primary, success, warning, danger, info, muted, ai.
 */
import { computed } from 'vue'

export type PillTone =
  | 'neutral'
  | 'primary'
  | 'success'
  | 'warning'
  | 'danger'
  | 'info'
  | 'muted'
  | 'ai'

const props = withDefaults(
  defineProps<{
    tone?: PillTone
    /** An optional icon slot is rendered before the text. */
    label?: string | null
  }>(),
  { tone: 'neutral', label: null },
)

const TONES: Record<PillTone, string> = {
  neutral: 'bg-surface-2 text-ink',
  primary: 'bg-primary-soft text-primary',
  success: 'bg-success-soft text-success',
  warning: 'bg-warning-soft text-warning',
  danger: 'bg-danger-soft text-danger',
  info: 'bg-info-soft text-info',
  muted: 'bg-surface-2 text-muted',
  ai: 'bg-ai-soft text-ai',
}

const classes = computed(() => [
  'inline-flex h-6 items-center gap-1 rounded-pill px-2.5 text-xs font-semibold leading-4',
  TONES[props.tone],
])
</script>

<template>
  <span :class="classes" data-testid="pill" :data-tone="tone">
    <slot name="icon" />
    <slot>{{ label }}</slot>
  </span>
</template>
