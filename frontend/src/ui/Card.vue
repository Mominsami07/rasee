<script setup lang="ts">
/**
 * A card surface (design-tracking.md 2 and 4.3): flat, 1px line border, radius xl and a
 * small shadow. Variants: plain (surface), tinted (surface-2), inverse (inverse/on-inverse),
 * accent (the Dark theme's gradient approval surface).
 */
import { computed } from 'vue'

export type CardVariant = 'plain' | 'tinted' | 'inverse' | 'accent'
export type CardPadding = 'none' | 'sm' | 'md'

const props = withDefaults(
  defineProps<{
    variant?: CardVariant
    padding?: CardPadding
    as?: string
  }>(),
  { variant: 'plain', padding: 'md', as: 'div' },
)

const VARIANTS: Record<CardVariant, string> = {
  plain: 'bg-surface text-ink border-line shadow-card',
  tinted: 'bg-surface-2 text-ink border-line',
  inverse: 'bg-inverse text-on-inverse border-transparent',
  accent: 'bg-surface-accent text-ink border-line',
}

const PADDINGS: Record<CardPadding, string> = {
  none: '',
  sm: 'p-5',
  md: 'p-6',
}

const classes = computed(() => [
  'rounded-xl border',
  VARIANTS[props.variant],
  PADDINGS[props.padding],
])
</script>

<template>
  <component :is="as" :class="classes">
    <slot />
  </component>
</template>
