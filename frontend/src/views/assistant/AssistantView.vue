<script setup lang="ts">
/**
 * The assistant chat at `/assistant` and `/assistant/:id` (design-tracking.md 3 R-05, image 6).
 *
 * Left: the ConversationDrawer (280px at ≥1280, 240px from 1024). Right: the chat pane of the
 * open conversation, with its header, the thread, and the composer. The route id is the source
 * of truth: opening a conversation navigates, and a deep link or reload loads it again.
 *
 * Truth comes from the action records: action cards are rendered from the recorded actions of
 * the conversation, never parsed from the assistant's text (D-008). Every text shown is data:
 * it is interpolated, never injected as markup.
 */
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import { Hourglass, Sparkles } from 'lucide-vue-next'
import { useAssistantStore, describeError } from '../../stores/assistant'
import { useSyncStore } from '../../stores/sync'
import { toApiError } from '../../stores/tasks'
import { MESSAGE_MAX_LENGTH } from '../../services/assistantApi'
import { buildTimeline } from '../../assistant/actionView'
import ChatMessage from '../../components/assistant/ChatMessage.vue'
import ActionCard from '../../components/assistant/ActionCard.vue'
import ConversationList from '../../components/assistant/ConversationList.vue'
import BaseButton from '../../ui/BaseButton.vue'

const route = useRoute()
const router = useRouter()
const store = useAssistantStore()
const sync = useSyncStore()
const {
  status,
  conversations,
  conversationsLoading,
  conversationsError,
  current,
  currentLoading,
  currentError,
  sending,
  pendingMessage,
  actionErrors,
  actionErrorCodes,
  actionNotices,
} = storeToRefs(store)

const draft = ref('')
const input = ref<HTMLTextAreaElement | null>(null)
const messageLog = ref<HTMLElement | null>(null)
const creating = ref(false)
const listActionError = ref<string | null>(null)

const routeId = computed(() => {
  const id = route.params.id
  return typeof id === 'string' && id !== '' ? id : null
})

const timeline = computed(() =>
  current.value ? buildTimeline(current.value.messages, current.value.actions) : [],
)

const remaining = computed(() => MESSAGE_MAX_LENGTH - draft.value.length)

const canSend = computed(
  () =>
    current.value !== null &&
    !sending.value &&
    store.isConfigured &&
    draft.value.trim() !== '' &&
    draft.value.length <= MESSAGE_MAX_LENGTH,
)

const statusBanner = computed(() => {
  if (status.value?.configured === false) {
    const reason = status.value.reason?.trim()
    return reason
      ? `The assistant is not configured: ${reason}`
      : 'The assistant is not configured. Set the AI options to use it.'
  }
  return null
})

/** The pending (optimistic or failed) user message, shown under the stored ones. */
const pendingLines = computed(() => (pendingMessage.value?.error ? describeError(pendingMessage.value.error) : []))

const sendError = computed(() => (pendingMessage.value?.error ? describeError(pendingMessage.value.error)[0] : null))

/** The header warning: how many actions below still wait for the user's approval. */
const pendingActions = computed(
  () => current.value?.actions.filter((action) => action.status === 'pendingApproval').length ?? 0,
)

const pendingWarning = computed(() => {
  const count = pendingActions.value
  if (count === 0) {
    return null
  }
  return count === 1
    ? '⧗ One action waits for your approval below.'
    : `⧗ ${count} actions wait for your approval below.`
})

async function focusInput(): Promise<void> {
  await nextTick()
  input.value?.focus()
}

async function scrollToBottom(): Promise<void> {
  await nextTick()
  const log = messageLog.value
  if (log) {
    log.scrollTop = log.scrollHeight
  }
}

/**
 * After a decision the server's answer is the only outcome there is. A successful approval of a
 * task change marks tasks and plan stale (the dashboard/plan and the task list refetch); a saved
 * memory marks memory stale. A failure marks nothing.
 */
function afterDecision(id: string, decision: 'approve' | 'reject'): void {
  const action = current.value?.actions.find((item) => item.id === id)
  if (!action || action.status !== 'approvedExecuted') {
    return
  }
  if (action.toolName === 'remember') {
    if ('memory' in sync.stale) {
      sync.markStale('memory')
    }
    return
  }
  sync.markStale('tasks', 'plan')
}

async function onSend(): Promise<void> {
  if (!canSend.value) {
    return
  }
  const text = draft.value
  draft.value = ''
  await store.send(text)
  await scrollToBottom()
  // After a failure the text is kept in the pending bubble with its Retry button; the input
  // keeps the focus so the next message can be typed at once.
  await focusInput()
}

async function onRetry(): Promise<void> {
  await store.retry()
  await scrollToBottom()
  await focusInput()
}

/** Enter sends, Shift+Enter inserts a newline. */
function onKeydown(event: KeyboardEvent): void {
  if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
    event.preventDefault()
    void onSend()
  }
}

function onNewConversation(): void {
  listActionError.value = null
  void (async () => {
    creating.value = true
    try {
      const id = await store.startConversation()
      await router.push(`/assistant/${id}`)
      await focusInput()
    } catch (caught) {
      listActionError.value = describeError(toApiError(caught)).join(' ')
    } finally {
      creating.value = false
    }
  })()
}

function onDeleteConversation(id: string): void {
  listActionError.value = null
  void (async () => {
    try {
      await store.removeConversation(id)
      if (routeId.value === id) {
        // The deleted one was open: the next conversation in the list, or the empty chat.
        const nextId = conversations.value[0]?.id ?? null
        await router.push(nextId ? `/assistant/${nextId}` : '/assistant')
      }
    } catch (caught) {
      listActionError.value = describeError(toApiError(caught)).join(' ')
    }
  })()
}

async function onApprove(id: string): Promise<void> {
  await store.approve(id)
  afterDecision(id, 'approve')
}

async function onReject(id: string): Promise<void> {
  await store.reject(id)
  afterDecision(id, 'reject')
}

watch(
  routeId,
  (id) => {
    if (id) {
      void store.openConversation(id)
    } else {
      store.clearCurrent()
    }
  },
  { immediate: true },
)

// Follow new messages while the conversation stays the same (load, send and reply).
watch(
  () => [current.value?.id, current.value?.messages.length, pendingMessage.value?.text],
  () => {
    void scrollToBottom()
  },
)

onMounted(() => {
  void store.loadStatus()
  void store.loadConversations()
  void focusInput()
})
</script>

<template>
  <section aria-labelledby="assistant-heading" class="min-w-0" data-testid="assistant-view">
    <h1 id="assistant-heading" class="text-[32px] font-extrabold leading-[38px] tracking-[-0.02em] text-ink">
      Assistant
    </h1>

    <div
      v-if="statusBanner"
      class="mt-3 min-w-0 rounded-xl border border-warning bg-warning-soft p-3 text-sm text-warning"
      role="status"
      data-testid="assistant-not-configured"
    >
      <p class="font-medium">{{ statusBanner }}</p>
      <p class="mt-1">
        Conversations can still be listed and deleted, but messages cannot be sent until the AI
        options are set.
      </p>
    </div>

    <p
      v-if="listActionError"
      class="mt-3 min-w-0 rounded-xl border border-danger bg-danger-soft p-2 text-sm text-danger"
      role="alert"
      data-testid="conversation-action-error"
    >
      {{ listActionError }}
    </p>

    <div class="mt-4 grid min-w-0 gap-4 lg:grid-cols-[240px_minmax(0,1fr)] xl:grid-cols-[280px_minmax(0,1fr)]">
      <ConversationList
        class="min-w-0"
        :conversations="conversations"
        :current-id="routeId"
        :loading="conversationsLoading"
        :error-message="conversationsError ? conversationsError.message : null"
        :creating="creating"
        :model="status?.model ?? null"
        @create="onNewConversation"
        @delete="onDeleteConversation"
        @retry="store.loadConversations()"
      />

      <div class="flex min-h-[32rem] min-w-0 flex-col rounded-xl border border-line bg-surface shadow-card">
        <div class="flex flex-wrap items-center justify-between gap-2 border-b border-line px-5 py-4">
          <h2 class="min-w-0 truncate text-[18px] font-bold tracking-[-0.01em] text-ink" data-testid="chat-title">
            {{ current ? current.title : 'Select or start a conversation' }}
          </h2>
          <p
            v-if="current && pendingWarning"
            class="flex items-center gap-1.5 text-xs font-semibold text-warning"
            role="status"
            data-testid="approval-warning"
          >
            {{ pendingWarning }}
          </p>
        </div>

        <div v-if="currentLoading" class="p-4 text-sm text-muted" data-testid="conversation-loading">
          Loading conversation…
        </div>

        <div
          v-else-if="currentError"
          class="m-3 min-w-0 rounded-xl border border-danger bg-danger-soft p-3 text-sm text-danger"
          role="alert"
          data-testid="conversation-error"
        >
          <p>{{ currentError.message }}</p>
          <BaseButton
            v-if="routeId"
            size="sm"
            variant="secondary"
            class="mt-2"
            @click="store.openConversation(routeId)"
          >
            Retry
          </BaseButton>
        </div>

        <template v-else>
          <ol
            ref="messageLog"
            class="min-h-40 flex-1 space-y-3 overflow-y-auto p-5"
            aria-live="polite"
            aria-relevant="additions text"
            aria-label="Conversation messages"
            data-testid="message-log"
          >
            <template v-for="item in timeline" :key="item.key">
              <ChatMessage v-if="item.kind === 'message'" :message="item.message" />
              <ActionCard
                v-else
                :action="item.action"
                :busy="store.isDeciding(item.action.id)"
                :decision-errors="actionErrors[item.action.id]"
                :decision-error-code="actionErrorCodes[item.action.id] ?? null"
                :notice="actionNotices[item.action.id] ?? null"
                @approve="onApprove"
                @reject="onReject"
              />
            </template>

            <li v-if="pendingMessage" class="flex min-w-0 justify-end" data-testid="pending-message">
              <div class="max-w-[70%] min-w-0 rounded-xl bg-inverse px-3.5 py-2.5 text-sm text-on-inverse">
                <p class="whitespace-pre-wrap break-words">{{ pendingMessage.text }}</p>
                <p v-if="sending" class="mt-1 text-xs opacity-70" data-testid="pending-sending">
                  Sending…
                </p>
                <template v-else-if="pendingMessage.error">
                  <p class="mt-1 text-xs font-semibold text-danger" data-testid="pending-failed">
                    Not sent
                  </p>
                  <ul class="mt-1 list-inside list-disc text-xs">
                    <li v-for="(line, index) in pendingLines" :key="`${line}-${index}`">
                      {{ line }}
                    </li>
                  </ul>
                  <button
                    type="button"
                    class="mt-2 rounded-pill border border-on-inverse/50 px-2.5 py-1 text-xs font-semibold text-on-inverse transition-colors duration-150 ease-out hover:bg-on-inverse/10 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
                    data-testid="retry-message"
                    @click="onRetry"
                  >
                    Retry
                  </button>
                </template>
              </div>
            </li>

            <li
              v-if="sending"
              class="flex min-w-0 items-center gap-2"
              role="status"
              data-testid="thinking"
            >
              <span
                class="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-pill bg-ai-soft text-ai"
                aria-hidden="true"
              >
                <Sparkles :size="13" />
              </span>
              <span class="w-40 animate-pulse rounded-xl bg-surface-2 px-3.5 py-2.5 text-xs text-muted">
                Thinking…
              </span>
            </li>

            <li
              v-if="timeline.length === 0 && !pendingMessage"
              class="text-sm text-muted"
              data-testid="chat-empty"
            >
              <span v-if="current">No messages yet. Ask something below.</span>
              <span v-else>Start a new conversation to chat with the assistant.</span>
            </li>
          </ol>

          <form class="min-w-0 border-t border-line p-4" @submit.prevent="onSend">
            <label for="assistant-input" class="sr-only">Your message</label>
            <div
              class="flex items-end gap-2 rounded-pill bg-surface-2 py-1.5 pl-4 pr-1.5 focus-within:ring-2 focus-within:ring-focus"
            >
              <textarea
                id="assistant-input"
                ref="input"
                v-model="draft"
                rows="1"
                :maxlength="MESSAGE_MAX_LENGTH"
                :disabled="sending || !store.isConfigured || !current"
                class="max-h-40 min-h-9 w-full min-w-0 resize-none bg-transparent py-2 text-sm text-ink placeholder:text-muted focus:outline-none disabled:opacity-60"
                :aria-invalid="draft.length > MESSAGE_MAX_LENGTH ? 'true' : undefined"
                placeholder="Message the assistant…"
                data-testid="message-input"
                @keydown="onKeydown"
              />
              <button
                type="submit"
                class="inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-pill bg-primary text-on-primary transition-colors duration-150 ease-out hover:bg-primary/94 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus disabled:pointer-events-none disabled:opacity-50"
                :disabled="!canSend"
                aria-label="Send"
                data-testid="send-message"
              >
                <svg
                  v-if="!sending"
                  width="16"
                  height="16"
                  viewBox="0 0 16 16"
                  fill="none"
                  aria-hidden="true"
                >
                  <path
                    d="M8 13V3M8 3L3.5 7.5M8 3l4.5 4.5"
                    stroke="currentColor"
                    stroke-width="1.8"
                    stroke-linecap="round"
                    stroke-linejoin="round"
                  />
                </svg>
                <Hourglass v-else :size="15" aria-hidden="true" />
              </button>
            </div>
            <div class="mt-1 flex flex-wrap items-center justify-between gap-2 px-2">
              <p class="text-xs text-muted">Enter sends, Shift+Enter adds a line break.</p>
              <p
                class="text-xs"
                :class="remaining < 200 ? 'text-warning' : 'text-muted'"
                data-testid="character-counter"
              >
                {{ draft.length }} / {{ MESSAGE_MAX_LENGTH }}
              </p>
            </div>
            <p v-if="sendError" class="mt-1 px-2 text-xs text-danger" data-testid="message-error-summary">
              {{ sendError }}
            </p>
          </form>
        </template>
      </div>
    </div>
  </section>
</template>
