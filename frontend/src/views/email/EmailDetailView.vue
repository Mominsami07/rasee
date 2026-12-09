<script setup lang="ts">
/**
 * One email at `/email/:id` (a deep link: the route id is the only source of truth).
 *
 * Headers, the plain text body and the thread (oldest first), then three AI actions that run only
 * on a click for this one message: summarize, find action items, draft a reply. Nothing is ever
 * sent to the AI provider for the list, and the AI never runs automatically.
 *
 * Every email text (subject, sender, body, summary, action item, draft) is untrusted data: it is
 * rendered with interpolation only, never as HTML, and URLs in it are not turned into links.
 */
import { computed, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useEmailStore } from '../../stores/email'
import { addressText, formatDate, importanceLabel, importanceTone } from '../../email/emailView'
import DraftEditor from '../../components/email/DraftEditor.vue'
import BaseButton from '../../ui/BaseButton.vue'
import Pill from '../../ui/Pill.vue'

const route = useRoute()
const store = useEmailStore()
const {
  selected,
  thread,
  messageLoading,
  threadLoading,
  messageError,
  threadError,
  summaries,
  summaryLoading,
  summaryError,
  proposals,
  proposalsLoading,
  proposalsError,
  cardStates,
  currentDraft,
} = storeToRefs(store)

const messageId = computed(() => {
  const id = route.params.id
  return typeof id === 'string' && id !== '' ? id : null
})

/** The thread's messages oldest first (the server already orders them; do not reorder). */
const threadMessages = computed(() => thread.value?.messages ?? [])

const showDraftEditor = computed(() => currentDraft.value !== null)

/** Editable values per proposal card (the user may change them before accepting). */
const cardInputs = ref<{ title: string; dueDate: string; notes: string }[]>([])

function resetCardInputs(): void {
  cardInputs.value = proposals.value.map((item) => ({
    title: item.title,
    dueDate: item.dueDate ?? '',
    notes: item.notes ?? '',
  }))
}

watch(proposals, resetCardInputs, { immediate: true })

function errorsForCard(index: number, field: 'title' | 'dueDate' | 'notes' | 'sourceMessageId'): string[] {
  return cardStates.value[index]?.fieldErrors[field] ?? []
}

function accept(index: number): void {
  const input = cardInputs.value[index]
  if (!input) {
    return
  }
  void store.acceptCard(index, {
    title: input.title,
    dueDate: input.dueDate.trim() === '' ? null : input.dueDate,
    notes: input.notes.trim() === '' ? null : input.notes,
  })
}

function onDraftReply(): void {
  if (selected.value) {
    void store.createReplyDraft(selected.value.id)
  }
}

watch(
  messageId,
  (id) => {
    if (id) {
      void store.openMessage(id)
    }
  },
  { immediate: true },
)
</script>

<template>
  <section
    aria-labelledby="message-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="email-detail-view"
  >
    <header class="flex flex-wrap items-start justify-between gap-3">
      <h1
        id="message-heading"
        class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
      >
        Email
      </h1>
      <BaseButton variant="secondary" size="sm" to="/email" data-testid="back-to-inbox">
        Back to the inbox
      </BaseButton>
    </header>

    <div
      v-if="messageLoading"
      class="mt-4 animate-pulse rounded-xl border border-line bg-surface p-6 shadow-card"
      role="status"
      data-testid="message-loading"
    >
      <span class="block h-4 w-1/2 rounded-pill bg-surface-2" />
      <span class="mt-3 block h-3 w-2/3 rounded-pill bg-surface-2" />
      <span class="mt-2 block h-3 w-1/3 rounded-pill bg-surface-2" />
      <span class="sr-only">Loading the message…</span>
    </div>

    <div
      v-else-if="messageError"
      class="mt-4 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
      role="alert"
      data-testid="message-error"
    >
      <p class="font-medium">{{ messageError.message }}</p>
      <BaseButton
        v-if="messageId"
        variant="secondary"
        size="sm"
        class="mt-2"
        @click="store.openMessage(messageId)"
      >
        Retry
      </BaseButton>
    </div>

    <template v-else-if="selected">
      <!-- The header card: subject, the addresses, the date and the badges. -->
      <article
        class="mt-4 min-w-0 rounded-xl border border-line bg-surface p-6 shadow-card"
        data-testid="message-detail"
      >
        <header class="min-w-0 border-b border-line pb-4">
          <h2
            class="min-w-0 break-words text-lg font-bold leading-[26px] tracking-[-0.01em]"
            data-testid="message-subject"
          >
            {{ selected.subject || '(no subject)' }}
          </h2>
          <dl class="mt-3 grid grid-cols-1 gap-x-3 gap-y-1 text-sm md:grid-cols-[auto_1fr]">
            <dt class="font-semibold text-muted">From</dt>
            <dd class="min-w-0 break-words" data-testid="message-from">{{ addressText(selected.from) }}</dd>
            <dt class="font-semibold text-muted">To</dt>
            <dd class="min-w-0 break-words" data-testid="message-to">
              {{ selected.to.map(addressText).join(', ') || 'Unknown' }}
            </dd>
            <template v-if="selected.cc.length > 0">
              <dt class="font-semibold text-muted">Cc</dt>
              <dd class="min-w-0 break-words">{{ selected.cc.map(addressText).join(', ') }}</dd>
            </template>
            <dt class="font-semibold text-muted">Date</dt>
            <dd class="font-mono text-[13px]" data-testid="message-date">{{ formatDate(selected.date) }}</dd>
          </dl>
          <div class="mt-3 flex flex-wrap items-center gap-1.5">
            <Pill :tone="importanceTone(selected.importance)" data-testid="message-importance">
              {{ importanceLabel(selected.importance) }}
            </Pill>
            <Pill v-if="selected.unread" tone="info">Unread</Pill>
            <Pill v-if="selected.bodyTruncated" tone="warning">
              The text was shortened by the server.
            </Pill>
          </div>
        </header>

        <div
          class="mt-4 min-w-0 whitespace-pre-wrap break-words text-sm"
          data-testid="message-body"
        >{{ selected.bodyText }}</div>
        <p v-if="selected.bodyText.trim() === ''" class="mt-2 text-sm text-muted">
          No readable text (the server found no plain text part).
        </p>

        <details
          v-if="selected.attachments.length > 0"
          class="mt-4 rounded-lg border border-line bg-surface-2 px-3 py-2 text-sm"
          data-testid="message-attachments"
        >
          <summary class="cursor-pointer font-semibold">Attachments ({{ selected.attachments.length }})</summary>
          <ul class="mt-1 list-inside list-disc text-muted">
            <li v-for="attachment in selected.attachments" :key="`${attachment.filename}-${attachment.size}`">
              {{ attachment.filename }} ({{ attachment.mimeType }}, {{ attachment.size }} bytes)
            </li>
          </ul>
        </details>
      </article>

      <section class="mt-5" aria-labelledby="thread-heading" data-testid="thread">
        <h2 id="thread-heading" class="text-lg font-bold tracking-[-0.01em]">Thread</h2>
        <p v-if="threadLoading" class="mt-2 text-sm text-muted" role="status" data-testid="thread-loading">
          Loading the thread…
        </p>
        <p
          v-else-if="threadError"
          class="mt-2 rounded-xl border border-danger bg-danger-soft p-3 text-sm text-danger"
          role="alert"
          data-testid="thread-error"
        >
          {{ threadError.message }}
        </p>
        <ol v-else class="mt-2 space-y-2" data-testid="thread-messages">
          <li
            v-for="message in threadMessages"
            :key="message.id"
            class="min-w-0 rounded-xl border border-line bg-surface p-4 text-sm shadow-card"
            :data-testid="`thread-message-${message.id}`"
          >
            <p class="flex flex-wrap items-center gap-2 text-xs text-muted">
              <span class="min-w-0 break-words font-semibold text-ink">{{ addressText(message.from) }}</span>
              <span class="font-mono">{{ formatDate(message.date) }}</span>
            </p>
            <p class="mt-2 min-w-0 whitespace-pre-wrap break-words">{{ message.bodyText }}</p>
          </li>
        </ol>
      </section>

      <section class="mt-5" aria-labelledby="ai-heading" data-testid="ai-actions">
        <h2 id="ai-heading" class="text-lg font-bold tracking-[-0.01em]">AI actions</h2>
        <p class="mt-1 text-sm text-muted">
          Each action sends this email's text to the AI provider. Nothing runs until you click.
        </p>

        <div class="mt-3 flex flex-wrap gap-2">
          <BaseButton
            variant="secondary"
            size="sm"
            :disabled="summaryLoading.message"
            data-testid="summarize-message"
            @click="store.summarize('message')"
          >
            {{ summaryLoading.message ? 'Summarizing…' : 'Summarize' }}
          </BaseButton>
          <BaseButton
            variant="secondary"
            size="sm"
            :disabled="summaryLoading.thread"
            data-testid="summarize-thread"
            @click="store.summarize('thread')"
          >
            {{ summaryLoading.thread ? 'Summarizing…' : 'Summarize thread' }}
          </BaseButton>
          <BaseButton
            variant="secondary"
            size="sm"
            :disabled="proposalsLoading"
            data-testid="find-action-items"
            @click="store.findActionItems()"
          >
            {{ proposalsLoading ? 'Looking for action items…' : 'Find action items' }}
          </BaseButton>
          <BaseButton variant="secondary" size="sm" data-testid="draft-reply" @click="onDraftReply">
            Draft a reply
          </BaseButton>
        </div>

        <!-- Summaries: the stored one is shown with its model and date; a new one replaces it. -->
        <div
          v-for="kind in (['message', 'thread'] as const)"
          :key="kind"
          class="mt-3 rounded-xl border border-info-soft bg-info-soft p-4 text-sm"
          :data-testid="`summary-${kind}`"
        >
          <p class="font-semibold text-ink">
            {{ kind === 'message' ? 'Message summary' : 'Thread summary' }}
          </p>
          <p
            v-if="summaryLoading[kind]"
            class="mt-1 text-muted"
            role="status"
            :data-testid="`summary-loading-${kind}`"
          >
            The AI is summarizing…
          </p>
          <p
            v-else-if="summaryError[kind]"
            class="mt-1 text-danger"
            role="alert"
            :data-testid="`summary-error-${kind}`"
          >
            {{ summaryError[kind]?.message }}
          </p>
          <template v-else-if="summaries[kind]">
            <p class="mt-1 min-w-0 whitespace-pre-wrap break-words" :data-testid="`summary-text-${kind}`">
              {{ summaries[kind]?.summary }}
            </p>
            <p class="mt-1 text-xs text-muted" :data-testid="`summary-meta-${kind}`">
              Model: {{ summaries[kind]?.model }} · {{ formatDate(summaries[kind]?.createdAt ?? '') }}
            </p>
          </template>
          <p v-else class="mt-1 text-muted" :data-testid="`summary-empty-${kind}`">
            No summary yet.
          </p>
        </div>

        <!-- Action items: proposals only; each card creates a task only through its button. -->
        <div class="mt-3" data-testid="action-items">
          <div
            v-if="proposalsError"
            class="rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
            role="alert"
            data-testid="action-items-error"
          >
            <p class="font-semibold">
              {{
                proposalsError.status === 502
                  ? 'The AI answer could not be read'
                  : proposalsError.message
              }}
            </p>
            <p v-if="proposalsError.status === 502" class="mt-1">
              Nothing was created. Try again.
            </p>
          </div>

          <ul v-else-if="proposals.length > 0" class="space-y-2">
            <li
              v-for="(proposal, index) in proposals"
              :key="`${proposal.title}-${index}`"
              class="rounded-xl border border-line bg-surface p-4 text-sm shadow-card"
              :data-testid="`action-item-${index}`"
            >
              <template v-if="cardStates[index]?.task">
                <p class="font-semibold text-success" data-testid="action-item-done">Task created</p>
                <RouterLink to="/tasks" class="text-primary underline" data-testid="action-item-task-link">
                  Open the task list
                </RouterLink>
              </template>

              <template v-else>
                <div class="space-y-3">
                  <div>
                    <label :for="`item-title-${index}`" class="text-[13px] font-semibold">Title</label>
                    <input
                      :id="`item-title-${index}`"
                      v-model="cardInputs[index].title"
                      type="text"
                      maxlength="200"
                      class="mt-1 w-full rounded-md border px-3 py-1.5 text-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
                      :class="errorsForCard(index, 'title').length > 0 ? 'border-danger' : 'border-line'"
                      :aria-invalid="errorsForCard(index, 'title').length > 0 ? 'true' : undefined"
                      :data-testid="`action-item-title-${index}`"
                    />
                    <p
                      v-for="(message, errorIndex) in errorsForCard(index, 'title')"
                      :key="`title-${errorIndex}`"
                      class="mt-1 text-xs text-danger"
                      :data-testid="`action-item-error-title-${index}`"
                    >
                      {{ message }}
                    </p>
                  </div>
                  <div>
                    <label :for="`item-due-${index}`" class="text-[13px] font-semibold">Due date</label>
                    <input
                      :id="`item-due-${index}`"
                      v-model="cardInputs[index].dueDate"
                      type="date"
                      class="mt-1 w-full rounded-md border px-3 py-1.5 text-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
                      :class="errorsForCard(index, 'dueDate').length > 0 ? 'border-danger' : 'border-line'"
                      :aria-invalid="errorsForCard(index, 'dueDate').length > 0 ? 'true' : undefined"
                      :data-testid="`action-item-due-${index}`"
                    />
                    <p
                      v-for="(message, errorIndex) in errorsForCard(index, 'dueDate')"
                      :key="`due-${errorIndex}`"
                      class="mt-1 text-xs text-danger"
                      :data-testid="`action-item-error-dueDate-${index}`"
                    >
                      {{ message }}
                    </p>
                  </div>
                  <div>
                    <label :for="`item-notes-${index}`" class="text-[13px] font-semibold">Notes</label>
                    <textarea
                      :id="`item-notes-${index}`"
                      v-model="cardInputs[index].notes"
                      rows="2"
                      class="mt-1 w-full rounded-md border border-line px-3 py-1.5 text-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
                      :data-testid="`action-item-notes-${index}`"
                    />
                    <p
                      v-for="(message, errorIndex) in errorsForCard(index, 'notes')"
                      :key="`notes-${errorIndex}`"
                      class="mt-1 text-xs text-danger"
                      :data-testid="`action-item-error-notes-${index}`"
                    >
                      {{ message }}
                    </p>
                  </div>
                </div>
                <p
                  v-for="(message, errorIndex) in cardStates[index]?.errors ?? []"
                  :key="`card-${errorIndex}`"
                  class="mt-1 text-xs text-danger"
                  data-testid="action-item-card-error"
                >
                  {{ message }}
                </p>
                <p
                  v-if="cardStates[index]?.fieldErrors.sourceMessageId"
                  class="mt-1 text-xs text-danger"
                  data-testid="action-item-error-sourceMessageId"
                >
                  {{ cardStates[index]?.fieldErrors.sourceMessageId?.join(' ') }}
                </p>
                <BaseButton
                  size="sm"
                  class="mt-3"
                  :disabled="cardStates[index]?.accepting"
                  :data-testid="`action-item-accept-${index}`"
                  @click="accept(index)"
                >
                  {{ cardStates[index]?.accepting ? 'Adding…' : 'Add as task' }}
                </BaseButton>
              </template>
            </li>
          </ul>
        </div>

        <!-- The reply draft editor opens once the AI proposed one. -->
        <div v-if="showDraftEditor" class="mt-4">
          <DraftEditor />
        </div>
      </section>
    </template>
  </section>
</template>
