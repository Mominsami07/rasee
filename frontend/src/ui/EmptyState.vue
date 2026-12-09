<script setup lang="ts">
/**
 * The empty state of a list or a card (design-tracking.md 2): a short title, a line of text
 * and an optional action slot. No illustration asset is used.
 */
withDefaults(
  defineProps<{
    title: string
    description?: string | null
  }>(),
  { description: null },
)
</script>

<template>
  <div
    class="flex flex-col items-center gap-2 rounded-xl border border-dashed border-line bg-surface px-6 py-10 text-center"
    data-testid="empty-state"
  >
    <p class="text-sm font-semibold text-ink">{{ title }}</p>
    <p v-if="description" class="max-w-sm text-sm text-muted">{{ description }}</p>
    <div v-if="$slots.default" class="mt-2">
      <slot />
    </div>
  </div>
</template>
