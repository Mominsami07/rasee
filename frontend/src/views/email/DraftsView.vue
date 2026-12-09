<script setup lang="ts">
/**
 * The local drafts at `/email/drafts`, filtered by status, with the editor of the selected one.
 * These are drafts the app stored; nothing exists in Gmail until one is approved.
 */
import { onMounted, ref } from 'vue'
import { storeToRefs } from 'pinia'
import { useEmailStore } from '../../stores/email'
import type { EmailDraftStatus } from '../../services/gmailApi'
import { draftStatusTone } from '../../email/emailView'
import DraftEditor from '../../components/email/DraftEditor.vue'
import BaseButton from '../../ui/BaseButton.vue'
import EmptyState from '../../ui/EmptyState.vue'
import FilterPill from '../../ui/FilterPill.vue'
import Pill from '../../ui/Pill.vue'

const store = useEmailStore()
const { drafts, draftsLoading, draftsError } = storeToRefs(store)

const status = ref<EmailDraftStatus | null>(null)

const statuses: { value: EmailDraftStatus | null; text: string }[] = [
  { value: null, text: 'All' },
  { value: 'proposed', text: 'Proposed' },
  { value: 'created', text: 'Created' },
  { value: 'failed', text: 'Failed' },
  { value: 'rejected', text: 'Rejected' },
  { value: 'approving', text: 'Approving' },
]

async function load(next: EmailDraftStatus | null = status.value): Promise<void> {
  status.value = next
  await store.loadDrafts(next)
}

async function open(id: string): Promise<void> {
  await store.openDraft(id)
}

onMounted(() => {
  void load(null)
})
</script>

<template>
  <section
    aria-labelledby="drafts-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="drafts-view"
  >
    <header class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1
          id="drafts-heading"
          class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
        >
          Email drafts
        </h1>
        <p class="mt-0.5 text-sm font-medium text-muted">
          These drafts live in this app only. A draft reaches Gmail only when you save it there, and it
          is never sent.
        </p>
      </div>
      <BaseButton variant="secondary" size="sm" to="/email" data-testid="back-to-inbox">
        Back to the inbox
      </BaseButton>
    </header>

    <div
      class="mt-5 flex flex-wrap gap-1.5"
      role="group"
      aria-label="Draft status"
      data-testid="draft-filters"
    >
      <FilterPill
        v-for="option in statuses"
        :key="option.text"
        :active="status === option.value"
        :data-testid="`draft-filter-${option.value ?? 'all'}`"
        @click="load(option.value)"
      >
        {{ option.text }}
      </FilterPill>
    </div>

    <div
      v-if="draftsError"
      class="mt-3 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
      role="alert"
      data-testid="drafts-error"
    >
      {{ draftsError.message }}
    </div>

    <p v-if="draftsLoading" class="mt-3 text-sm text-muted" role="status" data-testid="drafts-loading">
      Loading drafts…
    </p>

    <ul v-else-if="drafts.length > 0" class="mt-3 space-y-2" data-testid="drafts-list">
      <li v-for="draft in drafts" :key="draft.id">
        <button
          type="button"
          class="w-full rounded-xl border border-line bg-surface p-4 text-left text-sm text-ink shadow-card transition-colors duration-150 ease-out hover:bg-surface-2 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
          :data-testid="`draft-item-${draft.id}`"
          @click="open(draft.id)"
        >
          <span class="flex flex-wrap items-center gap-1.5">
            <Pill :tone="draftStatusTone(draft.status)" data-testid="draft-item-status">
              {{ draft.status }}
            </Pill>
            <span class="min-w-0 break-words text-[15px] font-semibold" data-testid="draft-item-subject">
              {{ draft.subject }}
            </span>
          </span>
          <span class="mt-1 block min-w-0 truncate text-xs text-muted">To: {{ draft.to }}</span>
        </button>
      </li>
    </ul>

    <EmptyState
      v-else
      class="mt-3"
      title="No draft with this status."
      description="Pick another status, or ask the AI for a reply draft from a message."
      data-testid="drafts-empty"
    />

    <div class="mt-5">
      <DraftEditor />
    </div>
  </section>
</template>
