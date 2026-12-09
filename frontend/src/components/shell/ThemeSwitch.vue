<script setup lang="ts">
/**
 * The theme switch (design-tracking.md 2 and 9): System / Periwinkle / Warm / Dark, bound to the
 * theme store (which persists the choice and applies <html data-theme>).
 *
 * - The full switch (the sidebar footer): a segmented control with the four options.
 * - `compact` (the mobile top bar, < 768px): one icon button whose aria-label names the current
 *   theme, opening a small menu with the same four options, so the top bar fits a 390px screen.
 */
import { computed, ref } from 'vue'
import { Sun } from 'lucide-vue-next'
import IconButton from '../../ui/IconButton.vue'
import SegmentedControl from '../../ui/SegmentedControl.vue'
import { useThemeStore, type ThemeChoice } from '../../stores/theme'

const props = withDefaults(defineProps<{ size?: 'sm' | 'md'; compact?: boolean }>(), {
  size: 'sm',
  compact: false,
})

const theme = useThemeStore()
const open = ref(false)

const options = [
  { value: 'system', label: 'System' },
  { value: 'periwinkle', label: 'Periwinkle' },
  { value: 'warm', label: 'Warm' },
  { value: 'dark', label: 'Dark' },
]

const choice = computed({
  get: () => theme.choice,
  set: (value: string) => theme.setChoice(value as ThemeChoice),
})

/** The name of the current choice, in the aria-label of the compact button. */
const currentLabel = computed(
  () => options.find((option) => option.value === theme.choice)?.label ?? 'System',
)

function choose(value: string): void {
  choice.value = value
  open.value = false
}
</script>

<template>
  <SegmentedControl
    v-if="!props.compact"
    v-model="choice"
    :options="options"
    label="Theme"
    :size="size"
    tone="soft"
    class="flex-wrap"
    data-testid="theme-switch"
  />

  <div v-else class="relative shrink-0" data-testid="theme-switch-compact">
    <IconButton
      :label="`Theme: ${currentLabel}`"
      size="sm"
      :active="open"
      data-testid="theme-switch-compact-button"
      @click="open = !open"
    >
      <Sun :size="16" aria-hidden="true" />
    </IconButton>

    <ul
      v-if="open"
      role="menu"
      aria-label="Theme"
      class="absolute right-0 z-50 mt-1 w-36 rounded-md border border-line bg-surface p-1 shadow-pop"
      data-testid="theme-switch-compact-menu"
    >
      <li v-for="option in options" :key="option.value" role="none">
        <button
          type="button"
          role="menuitemradio"
          :aria-checked="option.value === theme.choice ? 'true' : 'false'"
          class="flex w-full items-center justify-between rounded-sm px-2 py-1 text-left text-sm text-ink hover:bg-surface-2 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
          :class="option.value === theme.choice ? 'bg-primary-soft font-semibold text-primary' : ''"
          :data-value="option.value"
          @click="choose(option.value)"
        >
          {{ option.label }}
          <span v-if="option.value === theme.choice" aria-hidden="true">✓</span>
        </button>
      </li>
    </ul>
  </div>
</template>
