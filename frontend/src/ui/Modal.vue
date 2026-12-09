<script setup lang="ts">
/**
 * A modal dialog (design-tracking.md 2): role="dialog" + aria-modal, a focus trap, Esc closes,
 * and the focus returns to the element that opened it. The backdrop click closes too.
 */
import { nextTick, onBeforeUnmount, ref, watch } from 'vue'

const props = withDefaults(
  defineProps<{
    open: boolean
    /** The accessible name of the dialog. */
    title: string
    /** Hide the visible title (the caller renders its own heading). */
    hideTitle?: boolean
    /** Clicking the backdrop closes (a destructive confirm may want false). */
    closeOnBackdrop?: boolean
  }>(),
  { hideTitle: false, closeOnBackdrop: true },
)

const emit = defineEmits<{ close: [] }>()

const dialog = ref<HTMLElement | null>(null)
let previouslyFocused: HTMLElement | null = null

const FOCUSABLE =
  'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'

function focusable(): HTMLElement[] {
  if (!dialog.value) {
    return []
  }
  return Array.from(dialog.value.querySelectorAll<HTMLElement>(FOCUSABLE))
}

function close(): void {
  emit('close')
}

function onKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape') {
    event.stopPropagation()
    close()
    return
  }
  if (event.key !== 'Tab') {
    return
  }
  const elements = focusable()
  if (elements.length === 0) {
    event.preventDefault()
    dialog.value?.focus()
    return
  }
  const first = elements[0]
  const last = elements[elements.length - 1]
  const active = document.activeElement

  if (event.shiftKey && (active === first || active === dialog.value)) {
    event.preventDefault()
    last.focus()
  } else if (!event.shiftKey && active === last) {
    event.preventDefault()
    first.focus()
  }
}

watch(
  () => props.open,
  async (open) => {
    if (open) {
      previouslyFocused = document.activeElement as HTMLElement | null
      await nextTick()
      const elements = focusable()
      ;(elements[0] ?? dialog.value)?.focus()
    } else {
      previouslyFocused?.focus()
      previouslyFocused = null
    }
  },
  { immediate: true },
)

onBeforeUnmount(() => {
  previouslyFocused?.focus()
  previouslyFocused = null
})
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open"
      class="fixed inset-0 z-50 flex items-center justify-center bg-inverse/40 p-4"
      data-testid="modal-backdrop"
      @click.self="closeOnBackdrop && close()"
      @keydown="onKeydown"
    >
      <div
        ref="dialog"
        role="dialog"
        aria-modal="true"
        :aria-label="title"
        tabindex="-1"
        class="w-full max-w-md rounded-xl border border-line bg-surface p-6 text-ink shadow-pop outline-none"
        data-testid="modal"
      >
        <h2 v-if="!hideTitle" class="text-lg font-bold tracking-[-0.01em]">{{ title }}</h2>
        <div :class="hideTitle ? '' : 'mt-4'">
          <slot />
        </div>
      </div>
    </div>
  </Teleport>
</template>
