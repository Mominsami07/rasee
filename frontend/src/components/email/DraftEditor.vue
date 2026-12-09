<script setup lang="ts">
/**
 * The draft editor (one local reply draft).
 *
 * It is editable only while the draft is `proposed`. "Save to Gmail drafts" never calls the API
 * directly: it opens a confirm step with the exact sentence below, and only the confirm click
 * approves. The outcome line is the server's message, verbatim, and a failed draft says
 * "Not created" with its error code. There is no send action here, and none is ever added: this
 * app only ever creates a Gmail draft.
 */
import { computed, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useEmailStore } from '../../stores/email'
import BaseButton from '../../ui/BaseButton.vue'
import Pill from '../../ui/Pill.vue'

const CONFIRM_TEXT = 'This saves the reply as a draft in your Gmail. It will not be sent.'

const store = useEmailStore()
const {
  currentDraft,
  draftLoading,
  draftError,
  draftSaving,
  draftFieldErrors,
  draftOtherErrors,
  draftApproving,
  draftRejecting,
  draftDecision,
  draftIsProposed,
} = storeToRefs(store)

const to = ref('')
const subject = ref('')
const body = ref('')
const confirming = ref(false)

/** Keeps the fields in step with the stored draft (a reload or a decision replaces it). */
watch(
  currentDraft,
  (draft) => {
    to.value = draft?.to ?? ''
    subject.value = draft?.subject ?? ''
    body.value = draft?.body ?? ''
    confirming.value = false
  },
  { immediate: true },
)

const decisionResponse = computed(() => draftDecision.value?.response ?? null)
const decisionError = computed(() => draftDecision.value?.error ?? null)

/**
 * True while the fields differ from the stored draft. Approval must cover exactly what Gmail
 * will get, so it stays blocked until the edits are saved.
 */
const dirty = computed(() => {
  const draft = currentDraft.value
  if (!draft) {
    return false
  }
  return (
    to.value !== draft.to || subject.value !== draft.subject || body.value !== draft.body
  )
})

/** An edit while the confirm step is open closes it: the shown text would no longer match. */
watch(dirty, (changed) => {
  if (changed) {
    confirming.value = false
  }
})

function errorsFor(field: 'to' | 'subject' | 'body'): string[] {
  return draftFieldErrors.value[field] ?? []
}

function onSave(): void {
  void store.saveDraft({ to: to.value, subject: subject.value, body: body.value })
}

function onReject(): void {
  void store.rejectCurrentDraft()
}

function onOpenConfirm(): void {
  if (dirty.value) {
    return
  }
  confirming.value = true
}

function onConfirmApprove(): void {
  confirming.value = false
  void store.approveCurrentDraft()
}
</script>

<template>
  <section
    aria-labelledby="draft-heading"
    class="min-w-0 rounded-xl border border-line bg-surface p-6 shadow-card"
    data-testid="draft-editor"
  >
    <h2 id="draft-heading" class="text-lg font-bold tracking-[-0.01em]">Reply draft</h2>

    <p v-if="draftLoading" class="mt-2 text-sm text-muted" role="status" data-testid="draft-loading">
      Loading the draft…
    </p>

    <div
      v-else-if="draftError"
      class="mt-2 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
      role="alert"
      data-testid="draft-error"
    >
      <p>{{ draftError.message }}</p>
    </div>

    <template v-else-if="currentDraft">
      <p class="mt-1 flex flex-wrap items-center gap-1.5 text-sm text-muted" data-testid="draft-status">
        Status:
        <Pill tone="info"><span class="font-medium">{{ currentDraft.status }}</span></Pill>
        <template v-if="!draftIsProposed"> (read-only)</template>
      </p>

      <form class="mt-3 space-y-3" novalidate @submit.prevent="onSave">
        <div>
          <label for="draft-to" class="text-[13px] font-semibold">To</label>
          <input
            id="draft-to"
            v-model="to"
            type="text"
            maxlength="320"
            :readonly="!draftIsProposed"
            class="mt-1 w-full rounded-md border px-3 py-1.5 text-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus read-only:bg-surface-2"
            :class="errorsFor('to').length > 0 ? 'border-danger' : 'border-line'"
            :aria-invalid="errorsFor('to').length > 0 ? 'true' : undefined"
            data-testid="draft-to"
          />
          <p
            v-for="(message, index) in errorsFor('to')"
            :key="`to-${index}`"
            class="mt-1 text-xs text-danger"
            data-testid="draft-error-to"
          >
            {{ message }}
          </p>
        </div>

        <div>
          <label for="draft-subject" class="text-[13px] font-semibold">Subject</label>
          <input
            id="draft-subject"
            v-model="subject"
            type="text"
            maxlength="250"
            :readonly="!draftIsProposed"
            class="mt-1 w-full rounded-md border px-3 py-1.5 text-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus read-only:bg-surface-2"
            :class="errorsFor('subject').length > 0 ? 'border-danger' : 'border-line'"
            :aria-invalid="errorsFor('subject').length > 0 ? 'true' : undefined"
            data-testid="draft-subject"
          />
          <p
            v-for="(message, index) in errorsFor('subject')"
            :key="`subject-${index}`"
            class="mt-1 text-xs text-danger"
            data-testid="draft-error-subject"
          >
            {{ message }}
          </p>
        </div>

        <div>
          <label for="draft-body" class="text-[13px] font-semibold">Body</label>
          <textarea
            id="draft-body"
            v-model="body"
            rows="8"
            maxlength="20000"
            :readonly="!draftIsProposed"
            class="mt-1 w-full rounded-md border px-3 py-1.5 text-sm focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus read-only:bg-surface-2"
            :class="errorsFor('body').length > 0 ? 'border-danger' : 'border-line'"
            :aria-invalid="errorsFor('body').length > 0 ? 'true' : undefined"
            data-testid="draft-body"
          />
          <p
            v-for="(message, index) in errorsFor('body')"
            :key="`body-${index}`"
            class="mt-1 text-xs text-danger"
            data-testid="draft-error-body"
          >
            {{ message }}
          </p>
        </div>

        <ul
          v-if="draftOtherErrors.length > 0"
          class="list-inside list-disc text-sm text-danger"
          data-testid="draft-other-errors"
        >
          <li v-for="(message, index) in draftOtherErrors" :key="`${message}-${index}`">{{ message }}</li>
        </ul>

        <div v-if="draftIsProposed" class="flex flex-wrap items-center gap-2">
          <BaseButton type="submit" variant="secondary" size="sm" :disabled="draftSaving" data-testid="draft-save">
            {{ draftSaving ? 'Saving…' : 'Save' }}
          </BaseButton>
          <BaseButton
            variant="secondary"
            size="sm"
            :disabled="draftRejecting"
            data-testid="draft-reject"
            @click="onReject"
          >
            {{ draftRejecting ? 'Rejecting…' : 'Reject' }}
          </BaseButton>
          <BaseButton
            size="sm"
            :disabled="draftApproving || dirty"
            data-testid="draft-approve-open"
            @click="onOpenConfirm"
          >
            Save to Gmail drafts
          </BaseButton>
          <p v-if="dirty" class="text-sm text-warning" data-testid="draft-dirty-note">
            Save your changes first.
          </p>
        </div>
      </form>

      <div
        v-if="confirming"
        class="mt-3 rounded-xl border border-warning bg-warning-soft p-4"
        data-testid="approve-confirmation"
      >
        <dl class="mb-2 space-y-1 text-sm text-warning">
          <div class="flex gap-1">
            <dt class="font-semibold">To:</dt>
            <dd data-testid="approve-confirmation-to">{{ currentDraft.to }}</dd>
          </div>
          <div class="flex gap-1">
            <dt class="font-semibold">Subject:</dt>
            <dd data-testid="approve-confirmation-subject">{{ currentDraft.subject }}</dd>
          </div>
        </dl>
        <p class="text-sm font-medium text-warning" data-testid="approve-confirmation-text">{{ CONFIRM_TEXT }}</p>
        <div class="mt-3 flex flex-wrap gap-2">
          <BaseButton size="sm" :disabled="draftApproving" data-testid="approve-confirm" @click="onConfirmApprove">
            {{ draftApproving ? 'Saving…' : 'Save the draft to Gmail' }}
          </BaseButton>
          <BaseButton variant="secondary" size="sm" data-testid="approve-cancel" @click="confirming = false">
            Cancel
          </BaseButton>
        </div>
      </div>

      <p v-if="draftApproving" class="mt-3 text-sm text-muted" role="status" data-testid="approve-running">
        Saving the draft to Gmail…
      </p>

      <div
        v-if="decisionResponse"
        class="mt-3 rounded-xl border p-4 text-sm"
        :class="
          decisionResponse.status === 'created'
            ? 'border-success bg-success-soft text-success'
            : 'border-danger bg-danger-soft text-danger'
        "
        role="status"
        data-testid="draft-decision"
      >
        <p data-testid="draft-decision-message">{{ decisionResponse.message }}</p>
        <p v-if="decisionResponse.status === 'created'" class="mt-1" data-testid="draft-gmail-id">
          Gmail draft id: {{ decisionResponse.gmailDraftId }}
        </p>
        <p v-else class="mt-1 font-medium" data-testid="draft-not-created">
          Not created<template v-if="decisionResponse.errorCode"> ({{ decisionResponse.errorCode }})</template>
        </p>
      </div>

      <div
        v-if="decisionError"
        class="mt-3 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
        role="alert"
        data-testid="draft-decision-error"
      >
        <p>{{ decisionError.message }}</p>
      </div>

      <p class="mt-4 text-sm">
        <RouterLink to="/email/drafts" class="font-medium text-primary underline">All drafts</RouterLink>
      </p>
    </template>

    <p v-else class="mt-2 text-sm text-muted">No draft is open.</p>
  </section>
</template>
