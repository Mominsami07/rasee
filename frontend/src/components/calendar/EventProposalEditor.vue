<script setup lang="ts">
/**
 * The proposal editor (one local event proposal).
 *
 * It is editable only while the proposal is `proposed`. "Add to Google Calendar" never calls the
 * API directly: it opens a confirm step with the exact sentence below, and only the confirm click
 * approves. The outcome line is the server's message, verbatim, and a failed proposal says
 * "Not created" with its error code. There is no delete, no edit-in-Google and no invite action
 * here, and none is ever added: this app only ever creates one event, on approval.
 *
 * Every text is rendered as text only, and every field error of one answer is shown at once.
 */
import { computed, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { useCalendarStore } from '../../stores/calendar'
import {
  dateInZone,
  formatDayLabel,
  formatTime,
  formatTimeRange,
  isGoogleCalendarLink,
  proposalStatusTone,
  zonedDateTimeToRfc3339,
} from '../../calendar/calendarView'
import BaseButton from '../../ui/BaseButton.vue'
import Card from '../../ui/Card.vue'
import Pill from '../../ui/Pill.vue'
import Spinner from '../../ui/Spinner.vue'

const CONFIRM_TEXT = 'This creates the event in your Google Calendar. No invitations are sent.'

const store = useCalendarStore()
const {
  currentProposal,
  proposalLoading,
  proposalError,
  proposalSaving,
  proposalFieldErrors,
  proposalOtherErrors,
  proposalRejecting,
  proposalApproving,
  proposalDecision,
  proposalIsProposed,
} = storeToRefs(store)

const summary = ref('')
const date = ref('')
const startTime = ref('')
const endTime = ref('')
const location = ref('')
const description = ref('')
const confirming = ref(false)
const timeError = ref<string | null>(null)

const timeZone = computed(() => currentProposal.value?.timeZone ?? 'UTC')

/** Keeps the fields in step with the stored proposal (a reload or a decision replaces it). */
watch(
  currentProposal,
  (proposal) => {
    summary.value = proposal?.summary ?? ''
    location.value = proposal?.location ?? ''
    description.value = proposal?.description ?? ''
    date.value = proposal ? dateInZone(proposal.start, proposal.timeZone) : ''
    startTime.value = proposal ? formatTime(proposal.start, proposal.timeZone) : ''
    endTime.value = proposal ? formatTime(proposal.end, proposal.timeZone) : ''
    confirming.value = false
    timeError.value = null
  },
  { immediate: true },
)

const decisionResponse = computed(() => proposalDecision.value?.response ?? null)
const decisionError = computed(() => proposalDecision.value?.error ?? null)

const start = computed(() =>
  date.value && startTime.value ? zonedDateTimeToRfc3339(date.value, startTime.value, timeZone.value) : null,
)
const end = computed(() =>
  date.value && endTime.value ? zonedDateTimeToRfc3339(date.value, endTime.value, timeZone.value) : null,
)

/**
 * True while the fields differ from the stored proposal. Approval must cover exactly what Google
 * will get, so it stays blocked until the edits are saved.
 */
const dirty = computed(() => {
  const proposal = currentProposal.value
  if (!proposal) {
    return false
  }
  const sameInstant = (a: string | null, b: string): boolean =>
    a !== null && !Number.isNaN(Date.parse(a)) && Date.parse(a) === Date.parse(b)

  return (
    summary.value !== proposal.summary ||
    (location.value || null) !== proposal.location ||
    (description.value || null) !== proposal.description ||
    !sameInstant(start.value, proposal.start) ||
    !sameInstant(end.value, proposal.end)
  )
})

/** An edit while the confirm step is open closes it: the shown text would no longer match. */
watch(dirty, (changed) => {
  if (changed) {
    confirming.value = false
  }
})

const conflictText = computed(() => {
  const proposal = currentProposal.value
  if (!proposal) {
    return null
  }
  if (proposal.conflictCheck === 'unavailable') {
    return 'Conflict check unavailable'
  }
  if (proposal.conflictCheck !== 'checked' || proposal.conflictsWith.length === 0) {
    return null
  }
  const names = proposal.conflictsWith.map((entry) => entry.summary?.trim() || entry.id)
  return `Overlaps: ${names.join(', ')}`
})

const statusTone = computed(() =>
  currentProposal.value ? proposalStatusTone(currentProposal.value.status) : 'neutral',
)

function errorsFor(field: string): string[] {
  return proposalFieldErrors.value[field] ?? []
}

async function onSave(): Promise<void> {
  timeError.value = null
  if (start.value === null || end.value === null) {
    timeError.value = `That time does not exist on ${date.value} in ${timeZone.value} (the clock change). Pick another time.`
    return
  }
  await store.saveProposal({
    summary: summary.value,
    description: description.value.trim() === '' ? null : description.value,
    location: location.value.trim() === '' ? null : location.value,
    start: start.value,
    end: end.value,
  })
}

function onReject(): void {
  void store.rejectCurrentProposal()
}

function onOpenConfirm(): void {
  if (dirty.value) {
    return
  }
  confirming.value = true
}

function onConfirmApprove(): void {
  confirming.value = false
  void store.approveCurrentProposal()
}

function displayTime(startIso: string, endIso: string): string {
  return formatTimeRange(startIso, endIso, timeZone.value)
}
</script>

<template>
  <Card
    as="section"
    class="min-w-0"
    aria-labelledby="proposal-heading"
    data-testid="proposal-editor"
  >
    <div class="flex flex-wrap items-center justify-between gap-2">
      <h2 id="proposal-heading" class="text-lg font-bold tracking-[-0.01em] text-ink">
        Event proposal
      </h2>
      <Pill v-if="currentProposal" :tone="statusTone" data-testid="proposal-status-pill">
        {{ currentProposal.status }}
      </Pill>
    </div>

    <p v-if="proposalLoading" class="mt-3" role="status" data-testid="proposal-loading">
      <Spinner label="Loading the proposal…" />
    </p>

    <div
      v-else-if="proposalError"
      class="mt-3 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
      role="alert"
      data-testid="proposal-error"
    >
      <p class="font-medium">{{ proposalError.message }}</p>
    </div>

    <template v-else-if="currentProposal">
      <p class="mt-2 text-sm text-muted" data-testid="proposal-status">
        Status: <span class="font-semibold text-ink">{{ currentProposal.status }}</span>
        <template v-if="!proposalIsProposed"> (read-only)</template>
      </p>

      <p
        v-if="currentProposal.status === 'created'"
        class="mt-2 rounded-xl border border-success bg-success-soft p-3 text-sm font-medium text-success"
        data-testid="proposal-created-note"
      >
        This event was created in Google Calendar.
      </p>
      <p
        v-else-if="currentProposal.status === 'failed'"
        class="mt-2 rounded-xl border border-danger bg-danger-soft p-3 text-sm font-medium text-danger"
        data-testid="proposal-failed-note"
      >
        Not created<template v-if="currentProposal.errorCode"> ({{ currentProposal.errorCode }})</template>
      </p>
      <p
        v-else-if="currentProposal.status === 'rejected'"
        class="mt-2 rounded-xl border border-line bg-surface-2 p-3 text-sm font-medium text-muted"
        data-testid="proposal-rejected-note"
      >
        Rejected: nothing was created in Google Calendar.
      </p>

      <form class="mt-4 space-y-4" novalidate @submit.prevent="onSave">
        <div>
          <label for="proposal-summary" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            Summary
          </label>
          <input
            id="proposal-summary"
            v-model="summary"
            type="text"
            maxlength="200"
            :readonly="!proposalIsProposed"
            class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink read-only:opacity-70"
            :class="errorsFor('summary').length > 0 ? 'border-danger' : 'border-line'"
            :aria-invalid="errorsFor('summary').length > 0 ? 'true' : undefined"
            data-testid="proposal-summary"
          />
          <p
            v-for="(message, index) in errorsFor('summary')"
            :key="`summary-${index}`"
            class="mt-1 text-sm text-danger"
            data-testid="proposal-error-summary"
          >
            {{ message }}
          </p>
        </div>

        <div class="grid gap-3 md:grid-cols-3">
          <div>
            <label for="proposal-date" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
              Date
            </label>
            <input
              id="proposal-date"
              v-model="date"
              type="date"
              :readonly="!proposalIsProposed"
              class="mt-1.5 block h-9 w-full rounded-md border border-line bg-surface-2 px-3 text-sm text-ink read-only:opacity-70"
              data-testid="proposal-date"
            />
          </div>
          <div>
            <label for="proposal-start" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
              Start time
            </label>
            <input
              id="proposal-start"
              v-model="startTime"
              type="time"
              :readonly="!proposalIsProposed"
              class="mt-1.5 block h-9 w-full rounded-md border border-line bg-surface-2 px-3 text-sm text-ink read-only:opacity-70"
              data-testid="proposal-start"
            />
          </div>
          <div>
            <label for="proposal-end" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
              End time
            </label>
            <input
              id="proposal-end"
              v-model="endTime"
              type="time"
              :readonly="!proposalIsProposed"
              class="mt-1.5 block h-9 w-full rounded-md border border-line bg-surface-2 px-3 text-sm text-ink read-only:opacity-70"
              data-testid="proposal-end"
            />
          </div>
        </div>

        <p
          v-for="(message, index) in errorsFor('start')"
          :key="`start-${index}`"
          class="text-sm text-danger"
          data-testid="proposal-error-start"
        >
          {{ message }}
        </p>
        <p
          v-for="(message, index) in errorsFor('end')"
          :key="`end-${index}`"
          class="text-sm text-danger"
          data-testid="proposal-error-end"
        >
          {{ message }}
        </p>

        <div>
          <label for="proposal-location" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            Location
          </label>
          <input
            id="proposal-location"
            v-model="location"
            type="text"
            maxlength="300"
            :readonly="!proposalIsProposed"
            class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink read-only:opacity-70"
            :class="errorsFor('location').length > 0 ? 'border-danger' : 'border-line'"
            data-testid="proposal-location"
          />
          <p
            v-for="(message, index) in errorsFor('location')"
            :key="`location-${index}`"
            class="mt-1 text-sm text-danger"
            data-testid="proposal-error-location"
          >
            {{ message }}
          </p>
        </div>

        <div>
          <label for="proposal-description" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            Description
          </label>
          <textarea
            id="proposal-description"
            v-model="description"
            rows="3"
            maxlength="4000"
            :readonly="!proposalIsProposed"
            class="mt-1.5 block w-full rounded-md border bg-surface-2 px-3 py-2 text-sm text-ink read-only:opacity-70"
            :class="errorsFor('description').length > 0 ? 'border-danger' : 'border-line'"
            data-testid="proposal-description"
          />
          <p
            v-for="(message, index) in errorsFor('description')"
            :key="`description-${index}`"
            class="mt-1 text-sm text-danger"
            data-testid="proposal-error-description"
          >
            {{ message }}
          </p>
        </div>

        <p v-if="timeError" class="text-sm text-danger" role="alert" data-testid="proposal-time-error">
          {{ timeError }}
        </p>

        <ul
          v-if="proposalOtherErrors.length > 0"
          class="list-inside list-disc text-sm text-danger"
          data-testid="proposal-other-errors"
        >
          <li v-for="(message, index) in proposalOtherErrors" :key="`${message}-${index}`">{{ message }}</li>
        </ul>

        <div v-if="proposalIsProposed" class="flex flex-wrap items-center gap-2">
          <BaseButton
            type="submit"
            variant="secondary"
            :disabled="proposalSaving"
            data-testid="proposal-save"
          >
            {{ proposalSaving ? 'Saving…' : 'Save' }}
          </BaseButton>
          <BaseButton
            variant="secondary"
            :disabled="proposalRejecting"
            data-testid="proposal-reject"
            @click="onReject"
          >
            {{ proposalRejecting ? 'Rejecting…' : 'Reject' }}
          </BaseButton>
          <BaseButton
            :disabled="proposalApproving || dirty"
            data-testid="proposal-approve-open"
            @click="onOpenConfirm"
          >
            Add to Google Calendar
          </BaseButton>
          <p v-if="dirty" class="self-center text-sm font-medium text-warning" data-testid="proposal-dirty-note">
            Save your changes first.
          </p>
        </div>
      </form>

      <!-- The conflict check, before the confirm step. -->
      <p
        v-if="conflictText"
        class="mt-4 rounded-xl border border-warning bg-warning-soft p-3 text-sm font-medium text-warning"
        :data-testid="currentProposal.conflictCheck === 'unavailable' ? 'conflict-unavailable' : 'proposal-conflicts'"
      >
        {{ conflictText }}
      </p>

      <div
        v-if="confirming"
        class="mt-4 rounded-xl border border-warning bg-warning-soft p-4"
        data-testid="approve-confirmation"
      >
        <dl class="mb-2 space-y-1 text-sm text-warning">
          <div class="flex gap-1">
            <dt class="font-semibold">Summary:</dt>
            <dd data-testid="approve-confirmation-summary">{{ currentProposal.summary }}</dd>
          </div>
          <div class="flex gap-1">
            <dt class="font-semibold">Time:</dt>
            <dd data-testid="approve-confirmation-time">
              {{ formatDayLabel(dateInZone(currentProposal.start, timeZone)) }},
              {{ displayTime(currentProposal.start, currentProposal.end) }}
            </dd>
          </div>
        </dl>
        <p class="text-sm font-medium text-warning" data-testid="approve-confirmation-text">{{ CONFIRM_TEXT }}</p>
        <div class="mt-3 flex flex-wrap gap-2">
          <BaseButton
            variant="success"
            :disabled="proposalApproving"
            data-testid="approve-confirm"
            @click="onConfirmApprove"
          >
            {{ proposalApproving ? 'Creating…' : 'Create the event' }}
          </BaseButton>
          <BaseButton
            variant="secondary"
            data-testid="approve-cancel"
            @click="confirming = false"
          >
            Cancel
          </BaseButton>
        </div>
      </div>

      <p v-if="proposalApproving" class="mt-4" role="status" data-testid="approve-running">
        <Spinner label="Creating the event in Google Calendar…" />
      </p>

      <div
        v-if="decisionResponse"
        class="mt-4 rounded-xl border p-4 text-sm"
        :class="
          decisionResponse.status === 'created'
            ? 'border-success bg-success-soft text-success'
            : 'border-danger bg-danger-soft text-danger'
        "
        role="status"
        data-testid="proposal-decision"
      >
        <div class="flex flex-wrap items-center gap-2">
          <Pill :tone="proposalStatusTone(decisionResponse.status)" data-testid="proposal-decision-pill">
            {{ decisionResponse.status }}
          </Pill>
          <p class="min-w-0 font-medium" data-testid="proposal-decision-message">{{ decisionResponse.message }}</p>
        </div>
        <template v-if="decisionResponse.status === 'created'">
          <p class="mt-1" data-testid="proposal-google-event-id">
            Google event id: {{ decisionResponse.googleEventId }}
          </p>
          <a
            v-if="isGoogleCalendarLink(decisionResponse.htmlLink)"
            :href="decisionResponse.htmlLink"
            target="_blank"
            rel="noopener noreferrer"
            class="mt-1 inline-block font-semibold underline"
            data-testid="proposal-google-link"
          >
            Open in Google Calendar
          </a>
        </template>
        <p v-else class="mt-1 font-semibold" data-testid="proposal-not-created">
          Not created<template v-if="decisionResponse.errorCode"> ({{ decisionResponse.errorCode }})</template>
        </p>
      </div>

      <div
        v-if="decisionError"
        class="mt-4 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
        role="alert"
        data-testid="proposal-decision-error"
      >
        <p class="font-medium">{{ decisionError.message }}</p>
      </div>
    </template>

    <p v-else class="mt-2 text-sm text-muted">No proposal is open.</p>
  </Card>
</template>
