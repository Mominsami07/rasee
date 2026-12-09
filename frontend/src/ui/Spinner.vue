<script setup lang="ts">
/**
 * A loading spinner (design-tracking.md 2: "Spinner/Skeleton"). The label is announced by a
 * status region; the ring itself is decorative.
 */
import { LoaderCircle } from 'lucide-vue-next'

withDefaults(
  defineProps<{
    /** The text announced while loading. */
    label?: string
    size?: 'sm' | 'md'
  }>(),
  { label: 'Loading…', size: 'md' },
)
</script>

<template>
  <span class="inline-flex items-center gap-2 text-muted" role="status" data-testid="spinner">
    <LoaderCircle
      :size="size === 'sm' ? 14 : 18"
      aria-hidden="true"
      class="animate-spin"
    />
    <span :class="size === 'sm' ? 'text-xs' : 'text-sm'">{{ label }}</span>
  </span>
</template>
