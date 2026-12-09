<script setup lang="ts">
/**
 * A native <select> in a pill (design-tracking.md 4.4 "Inputs"): the platform menu stays
 * (keyboard and screen readers work), only the look is ours. A chevron sits on the right.
 */
import { ChevronDown } from 'lucide-vue-next'

export interface SelectOption {
  value: string
  label: string
}

withDefaults(
  defineProps<{
    modelValue: string
    options: SelectOption[]
    /** The accessible name (visually hidden when no visible <label> is used). */
    label: string
    id?: string | null
    disabled?: boolean
    /** Placeholder option shown when the value is ''. */
    placeholder?: string | null
  }>(),
  { id: null, disabled: false, placeholder: null },
)

const emit = defineEmits<{ 'update:modelValue': [value: string] }>()

function onChange(event: Event): void {
  emit('update:modelValue', (event.target as HTMLSelectElement).value)
}
</script>

<template>
  <span class="relative inline-flex items-center">
    <select
      :id="id ?? undefined"
      :value="modelValue"
      :aria-label="label"
      :disabled="disabled"
      class="h-8 appearance-none rounded-pill bg-surface-2 pl-3 pr-8 text-[13px] font-semibold text-ink transition-colors duration-150 ease-out hover:bg-line/60 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:pointer-events-none disabled:opacity-50"
      data-testid="select-pill"
      @change="onChange"
    >
      <option v-if="placeholder !== null" value="">{{ placeholder }}</option>
      <option v-for="option in options" :key="option.value" :value="option.value">
        {{ option.label }}
      </option>
    </select>
    <ChevronDown
      :size="14"
      aria-hidden="true"
      class="pointer-events-none absolute right-2.5 text-muted"
    />
  </span>
</template>
