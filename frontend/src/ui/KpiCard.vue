<script setup lang="ts">
/**
 * A KPI number card of the dashboard row (design-tracking.md 4.2 "KPI number"): a small
 * label, a big number and an optional hint line, on a tinted surface per tone.
 */
import { computed } from 'vue'
import type { PillTone } from './Pill.vue'

const props = withDefaults(
  defineProps<{
    label: string
    value: string | number
    hint?: string | null
    tone?: PillTone
  }>(),
  { hint: null, tone: 'neutral' },
)

const TONES: Record<PillTone, string> = {
  neutral: 'bg-surface text-ink border-line',
  primary: 'bg-primary-soft text-ink border-transparent',
  success: 'bg-success-soft text-ink border-transparent',
  warning: 'bg-warning-soft text-ink border-transparent',
  danger: 'bg-danger-soft text-ink border-transparent',
  info: 'bg-info-soft text-ink border-transparent',
  muted: 'bg-surface-2 text-ink border-line',
  ai: 'bg-ai-soft text-ink border-transparent',
}

const classes = computed(() => ['rounded-xl border p-5', TONES[props.tone]])
</script>

<template>
  <div :class="classes" data-testid="kpi-card">
    <p class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">{{ label }}</p>
    <p class="mt-1.5 text-[28px] font-extrabold leading-8 tracking-[-0.01em] font-mono">
      {{ value }}
    </p>
    <p v-if="hint" class="mt-1 text-xs font-medium text-muted">{{ hint }}</p>
  </div>
</template>
