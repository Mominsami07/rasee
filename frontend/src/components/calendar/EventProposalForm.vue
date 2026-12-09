<script setup lang="ts">
/**
 * The "New event" form: it only stores a local proposal (the backend creates nothing in Google
 * Calendar here). The date and the times are wall-clock values in the time zone of the calendar
 * the API reported, so they are turned into RFC3339 with that zone's offset for that date
 * (a DST date gets the right offset).
 *
 * Every field error of a 400 is shown at once, next to its field.
 */
import { computed, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useCalendarStore } from '../../stores/calendar'
import { zonedDateTimeToRfc3339 } from '../../calendar/calendarView'
import BaseButton from '../../ui/BaseButton.vue'
import Card from '../../ui/Card.vue'

const props = defineProps<{ timeZone: string; defaultDate: string | null }>()
const emit = defineEmits<{ created: [id: string]; close: [] }>()

const store = useCalendarStore()
const { creating, createError, createFieldErrors, createdProposal } = storeToRefs(store)

const summary = ref('')
const date = ref(props.defaultDate ?? '')
const startTime = ref('09:00')
const endTime = ref('10:00')
const location = ref('')
const description = ref('')
/** Set when a time cannot be expressed in the zone (the hour skipped by a DST change). */
const timeError = ref<string | null>(null)

const start = computed(() => zonedDateTimeToRfc3339(date.value, startTime.value, props.timeZone))
const end = computed(() => zonedDateTimeToRfc3339(date.value, endTime.value, props.timeZone))

const zoneText = computed(() => `Times are in ${props.timeZone}.`)

function errorsFor(field: string): string[] {
  return createFieldErrors.value[field] ?? []
}

async function onSubmit(): Promise<void> {
  timeError.value = null
  if (start.value === null || end.value === null) {
    timeError.value = `That time does not exist on ${date.value} in ${props.timeZone} (the clock change). Pick another time.`
    return
  }

  const created = await store.createNewProposal({
    summary: summary.value,
    description: description.value.trim() === '' ? null : description.value,
    location: location.value.trim() === '' ? null : location.value,
    start: start.value,
    end: end.value,
  })
  if (created) {
    emit('created', created.id)
  }
}

function onClose(): void {
  emit('close')
}
</script>

<template>
  <Card
    as="section"
    class="mt-4"
    aria-labelledby="new-event-heading"
    data-testid="new-event-form"
  >
    <h2 id="new-event-heading" class="text-lg font-bold tracking-[-0.01em] text-ink">New event</h2>
    <p class="mt-1 text-sm text-muted">
      This only stores a proposal in this app. Nothing is created in Google Calendar until you
      approve it.
    </p>
    <p class="mt-1 font-mono text-xs font-medium text-muted" data-testid="new-event-zone">{{ zoneText }}</p>

    <form class="mt-4 space-y-4" novalidate @submit.prevent="onSubmit">
      <div>
        <label for="new-event-summary" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
          Summary
        </label>
        <input
          id="new-event-summary"
          v-model="summary"
          type="text"
          maxlength="200"
          class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink"
          :class="errorsFor('summary').length > 0 ? 'border-danger' : 'border-line'"
          :aria-invalid="errorsFor('summary').length > 0 ? 'true' : undefined"
          data-testid="new-event-summary"
        />
        <p
          v-for="(message, index) in errorsFor('summary')"
          :key="`summary-${index}`"
          class="mt-1 text-sm text-danger"
          data-testid="new-event-error-summary"
        >
          {{ message }}
        </p>
      </div>

      <div class="grid gap-3 md:grid-cols-3">
        <div>
          <label for="new-event-date" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            Date
          </label>
          <input
            id="new-event-date"
            v-model="date"
            type="date"
            class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink"
            :class="errorsFor('start').length > 0 || errorsFor('end').length > 0 ? 'border-danger' : 'border-line'"
            data-testid="new-event-date"
          />
        </div>
        <div>
          <label for="new-event-start" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            Start time
          </label>
          <input
            id="new-event-start"
            v-model="startTime"
            type="time"
            class="mt-1.5 block h-9 w-full rounded-md border border-line bg-surface-2 px-3 text-sm text-ink"
            data-testid="new-event-start"
          />
        </div>
        <div>
          <label for="new-event-end" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            End time
          </label>
          <input
            id="new-event-end"
            v-model="endTime"
            type="time"
            class="mt-1.5 block h-9 w-full rounded-md border border-line bg-surface-2 px-3 text-sm text-ink"
            data-testid="new-event-end"
          />
        </div>
      </div>

      <p
        v-for="(message, index) in errorsFor('start')"
        :key="`start-${index}`"
        class="text-sm text-danger"
        data-testid="new-event-error-start"
      >
        {{ message }}
      </p>
      <p
        v-for="(message, index) in errorsFor('end')"
        :key="`end-${index}`"
        class="text-sm text-danger"
        data-testid="new-event-error-end"
      >
        {{ message }}
      </p>

      <div>
        <label for="new-event-location" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
          Location
        </label>
        <input
          id="new-event-location"
          v-model="location"
          type="text"
          maxlength="300"
          class="mt-1.5 block h-9 w-full rounded-md border bg-surface-2 px-3 text-sm text-ink"
          :class="errorsFor('location').length > 0 ? 'border-danger' : 'border-line'"
          data-testid="new-event-location"
        />
        <p
          v-for="(message, index) in errorsFor('location')"
          :key="`location-${index}`"
          class="mt-1 text-sm text-danger"
          data-testid="new-event-error-location"
        >
          {{ message }}
        </p>
      </div>

      <div>
        <label for="new-event-description" class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
          Description
        </label>
        <textarea
          id="new-event-description"
          v-model="description"
          rows="3"
          maxlength="4000"
          class="mt-1.5 block w-full rounded-md border bg-surface-2 px-3 py-2 text-sm text-ink"
          :class="errorsFor('description').length > 0 ? 'border-danger' : 'border-line'"
          data-testid="new-event-description"
        />
        <p
          v-for="(message, index) in errorsFor('description')"
          :key="`description-${index}`"
          class="mt-1 text-sm text-danger"
          data-testid="new-event-error-description"
        >
          {{ message }}
        </p>
      </div>

      <p v-if="timeError" class="text-sm text-danger" role="alert" data-testid="new-event-time-error">
        {{ timeError }}
      </p>

      <p
        v-for="(message, index) in errorsFor('body')"
        :key="`body-${index}`"
        class="text-sm text-danger"
        data-testid="new-event-error-body"
      >
        {{ message }}
      </p>

      <div
        v-if="createError && Object.keys(createFieldErrors).length === 0"
        class="rounded-xl border border-danger bg-danger-soft p-3 text-sm font-medium text-danger"
        role="alert"
        data-testid="new-event-error"
      >
        {{ createError.message }}
      </div>

      <div
        v-if="createdProposal"
        class="rounded-xl border border-success bg-success-soft p-3 text-sm font-medium text-success"
        role="status"
        data-testid="new-event-created"
      >
        Proposal stored. Nothing was sent to Google Calendar.
        <RouterLink :to="`/calendar/proposals/${createdProposal.id}`" class="ml-1 underline">
          Open the proposal
        </RouterLink>
      </div>

      <div class="flex flex-wrap gap-2">
        <BaseButton type="submit" :disabled="creating" data-testid="new-event-submit">
          {{ creating ? 'Storing…' : 'Store the proposal' }}
        </BaseButton>
        <BaseButton variant="secondary" data-testid="new-event-cancel" @click="onClose">
          Cancel
        </BaseButton>
      </div>
    </form>
  </Card>
</template>
