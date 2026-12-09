<script setup lang="ts">
/**
 * The toast region (design-tracking.md 2): renders the queue of useToast() as live status
 * messages, bottom right. Each toast can be dismissed.
 */
import { useToast } from './useToast'

const { toasts, dismiss } = useToast()

const TONES: Record<string, string> = {
  neutral: 'bg-surface text-ink border-line',
  success: 'bg-success-soft text-success border-transparent',
  warning: 'bg-warning-soft text-warning border-transparent',
  danger: 'bg-danger-soft text-danger border-transparent',
}
</script>

<template>
  <div
    class="pointer-events-none fixed inset-x-4 bottom-4 z-50 flex flex-col items-end gap-2 sm:left-auto"
    role="region"
    aria-label="Notifications"
    data-testid="toast-region"
  >
    <div
      v-for="toast in toasts"
      :key="toast.id"
      role="status"
      aria-live="polite"
      class="pointer-events-auto flex max-w-sm items-center gap-3 rounded-lg border px-4 py-3 text-sm font-medium shadow-pop"
      :class="TONES[toast.tone]"
      data-testid="toast"
    >
      <span class="min-w-0">{{ toast.text }}</span>
      <button
        type="button"
        class="ml-auto shrink-0 rounded-pill px-2 text-xs font-semibold opacity-70 hover:opacity-100 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
        aria-label="Dismiss"
        @click="dismiss(toast.id)"
      >
        ✕
      </button>
    </div>
  </div>
</template>
