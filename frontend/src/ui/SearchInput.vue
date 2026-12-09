<script setup lang="ts">
/**
 * The pill search field (design-tracking.md 4.4): surface-2 fill, no border until focus,
 * a search icon, an optional clear button. Enter submits (search) and Escape clears.
 */
import { Search, X } from 'lucide-vue-next'

withDefaults(
  defineProps<{
    modelValue: string
    placeholder?: string
    label?: string
    id?: string | null
    disabled?: boolean
  }>(),
  { placeholder: 'Search…', label: 'Search', id: null, disabled: false },
)

const emit = defineEmits<{
  'update:modelValue': [value: string]
  search: [value: string]
  clear: []
}>()

function onInput(event: Event): void {
  emit('update:modelValue', (event.target as HTMLInputElement).value)
}

function onKeydown(event: KeyboardEvent): void {
  if (event.key === 'Enter') {
    emit('search', (event.target as HTMLInputElement).value)
  } else if (event.key === 'Escape') {
    emit('update:modelValue', '')
    emit('clear')
  }
}
</script>

<template>
  <div
    class="flex h-9 items-center gap-2 rounded-pill bg-surface-2 px-3 text-ink transition-shadow duration-150 ease-out focus-within:ring-2 focus-within:ring-focus"
    data-testid="search-input"
  >
    <Search :size="16" aria-hidden="true" class="shrink-0 text-muted" />
    <input
      :id="id ?? undefined"
      type="search"
      :value="modelValue"
      :placeholder="placeholder"
      :aria-label="label"
      :disabled="disabled"
      class="h-full w-full min-w-0 bg-transparent text-sm outline-none placeholder:text-muted disabled:cursor-not-allowed"
      @input="onInput"
      @keydown="onKeydown"
    />
    <button
      v-if="modelValue !== ''"
      type="button"
      class="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-pill text-muted hover:bg-line/60 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
      aria-label="Clear search"
      @click="
        () => {
          emit('update:modelValue', '')
          emit('clear')
        }
      "
    >
      <X :size="14" aria-hidden="true" />
    </button>
  </div>
</template>
