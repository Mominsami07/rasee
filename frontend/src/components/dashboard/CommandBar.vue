<script setup lang="ts">
/**
 * The command bar (design-tracking.md 3 R-02, image 2): "Ask the assistant to plan, draft or
 * reschedule…".
 *
 * - Ctrl+K / Cmd+K focuses the input (listened on the window while mounted).
 * - Enter submits: the view creates a conversation, sends the message through the assistant
 *   store and navigates to it. An empty input does nothing.
 * - The input and the send button are disabled while sending; errors are shown inline.
 *
 * The text is the user's own: it is interpolated, never rendered as markup.
 */
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { ArrowUp, Command } from 'lucide-vue-next'
import BaseButton from '../../ui/BaseButton.vue'
import Spinner from '../../ui/Spinner.vue'

withDefaults(
  defineProps<{
    sending?: boolean
    error?: string | null
  }>(),
  { sending: false, error: null },
)

const emit = defineEmits<{ submit: [text: string] }>()

const draft = ref('')
const input = ref<HTMLInputElement | null>(null)

function focus(): void {
  input.value?.focus()
}

function onGlobalKeydown(event: KeyboardEvent): void {
  if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
    event.preventDefault()
    focus()
  }
}

function onSubmit(): void {
  const text = draft.value.trim()
  if (text === '') {
    return
  }
  emit('submit', text)
}

onMounted(() => {
  if (typeof window !== 'undefined') {
    window.addEventListener('keydown', onGlobalKeydown)
  }
})

onBeforeUnmount(() => {
  if (typeof window !== 'undefined') {
    window.removeEventListener('keydown', onGlobalKeydown)
  }
})

defineExpose({ focus })
</script>

<template>
  <form
    class="flex h-12 items-center gap-2 rounded-pill border border-line bg-surface px-4 shadow-card focus-within:ring-2 focus-within:ring-focus"
    role="search"
    aria-label="Ask the assistant"
    data-testid="command-bar"
    @submit.prevent="onSubmit"
  >
    <Command :size="16" aria-hidden="true" class="shrink-0 text-muted" />
    <input
      ref="input"
      v-model="draft"
      type="text"
      :disabled="sending"
      :aria-label="'Ask the assistant'"
      placeholder="Ask the assistant to plan, draft or reschedule…"
      class="h-full w-full min-w-0 bg-transparent text-sm text-ink outline-none placeholder:text-muted disabled:cursor-not-allowed"
      data-testid="command-input"
    />
    <kbd
      class="hidden shrink-0 rounded-sm border border-line px-1.5 py-0.5 font-mono text-[11px] text-muted md:inline"
      aria-hidden="true"
    >
      Ctrl K
    </kbd>
    <BaseButton
      type="submit"
      size="sm"
      :disabled="sending || draft.trim() === ''"
      data-testid="command-send"
    >
      <ArrowUp :size="14" aria-hidden="true" />
      <span class="sr-only">Send</span>
    </BaseButton>
  </form>

  <p v-if="sending" class="mt-1 px-4" data-testid="command-sending">
    <Spinner label="Opening the conversation…" size="sm" />
  </p>
  <p
    v-if="error"
    class="mt-1 px-4 text-xs font-medium text-danger"
    role="alert"
    data-testid="command-error"
  >
    {{ error }}
  </p>
</template>
