<script setup lang="ts">
/**
 * One calendar event at `/calendar/events/:id` (a deep link: the route id is the only source of
 * truth).
 *
 * The event is shown as TEXT ONLY: summary, time, location, the plain-text description in
 * pre-wrap and the organizer note. The htmlLink is offered only when it is a Google Calendar
 * link (`https://www.google.com/calendar/…` or `https://calendar.google.com/…`); anything else
 * (including `javascript:`) is never turned into an anchor.
 *
 * Every text comes from Google and is untrusted data: it is rendered with interpolation only.
 * Times are shown with the offset the event itself carries (the detail response has no window
 * zone), never in the browser's zone.
 */
import { computed, watch } from 'vue'
import { useRoute } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useCalendarStore } from '../../stores/calendar'
import {
  formatWallDay,
  formatWallTimeRange,
  isDeclined,
  isGoogleCalendarLink,
  offsetOf,
} from '../../calendar/calendarView'
import BaseButton from '../../ui/BaseButton.vue'
import Card from '../../ui/Card.vue'
import Pill from '../../ui/Pill.vue'
import Spinner from '../../ui/Spinner.vue'

const route = useRoute()
const store = useCalendarStore()
const { selectedEvent, eventLoading, eventError, eventMode } = storeToRefs(store)

const eventId = computed(() => {
  const id = route.params.id
  return typeof id === 'string' && id !== '' ? id : null
})

const event = computed(() => selectedEvent.value)

const offsetText = computed(() => (event.value ? (offsetOf(event.value.start) ?? '') : ''))

const dayText = computed(() => (event.value ? formatWallDay(event.value.start) : ''))

const timeText = computed(() =>
  event.value
    ? event.value.allDay
      ? 'All day'
      : formatWallTimeRange(event.value.start, event.value.end)
    : '',
)

const busyText = computed(() => {
  const item = event.value
  if (!item) {
    return ''
  }
  if (item.allDay) {
    return 'All-day event'
  }
  if (isDeclined(item)) {
    return 'Declined'
  }
  return item.busy ? 'Busy' : 'Free'
})

/** The tone of the status pill: a declined event is muted, an all-day one is neutral. */
const statusTone = computed<'muted' | 'primary' | 'neutral'>(() => {
  const item = event.value
  if (!item) return 'neutral'
  if (isDeclined(item)) return 'muted'
  if (item.busy) return 'primary'
  return 'neutral'
})

watch(
  eventId,
  (id) => {
    if (id) {
      void store.openEvent(id)
    }
  },
  { immediate: true },
)
</script>

<template>
  <section
    aria-labelledby="event-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="event-view"
  >
    <header class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1
          id="event-heading"
          class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
        >
          Calendar event
        </h1>
        <p class="mt-0.5 text-sm font-medium text-muted">
          One event, as Google Calendar reports it.
        </p>
      </div>
      <div class="flex shrink-0 items-center gap-2">
        <BaseButton variant="secondary" size="sm" to="/calendar" data-testid="back-to-calendar">
          Back to the calendar
        </BaseButton>
      </div>
    </header>

    <p
      v-if="eventMode === 'fake'"
      class="mt-4 rounded-xl border border-line bg-surface-2 px-4 py-2 text-sm font-medium text-ink"
      data-testid="fake-banner"
    >
      Demo calendar: synthetic events
    </p>

    <p v-if="eventLoading" class="mt-5" role="status" data-testid="event-loading">
      <Spinner label="Loading the event…" />
    </p>

    <div
      v-else-if="eventError"
      class="mt-5 rounded-xl border border-danger bg-danger-soft p-4 text-sm text-danger"
      role="alert"
      data-testid="event-error"
    >
      <p class="font-medium">{{ eventError.message }}</p>
      <BaseButton
        v-if="eventId"
        variant="secondary"
        size="sm"
        class="mt-2"
        data-testid="event-retry"
        @click="store.openEvent(eventId)"
      >
        Retry
      </BaseButton>
    </div>

    <Card v-else-if="event" as="article" class="mt-5 min-w-0" data-testid="event-detail">
      <header class="min-w-0 border-b border-line pb-4">
        <div class="flex flex-wrap items-start justify-between gap-2">
          <h2
            class="min-w-0 break-words text-lg font-bold tracking-[-0.01em] text-ink"
            data-testid="event-summary"
          >
            {{ event.summary || '(no title)' }}
          </h2>
          <Pill :tone="statusTone" data-testid="event-status-pill">{{ busyText }}</Pill>
        </div>
        <dl class="mt-3 grid grid-cols-1 gap-x-6 gap-y-2 text-sm lg:grid-cols-[auto_1fr]">
          <dt class="font-medium text-muted">When</dt>
          <dd class="text-ink" data-testid="event-time">
            {{ dayText }}, {{ timeText }}
            <span v-if="offsetText" class="font-mono text-muted" data-testid="event-zone">(UTC{{ offsetText }})</span>
          </dd>
          <dt class="font-medium text-muted">Status</dt>
          <dd class="text-ink" data-testid="event-status">{{ busyText }}</dd>
          <template v-if="event.location">
            <dt class="font-medium text-muted">Location</dt>
            <dd class="min-w-0 break-words text-ink" data-testid="event-location">{{ event.location }}</dd>
          </template>
          <template v-if="event.organizerSelf">
            <dt class="font-medium text-muted">Organizer</dt>
            <dd class="text-ink" data-testid="event-organizer">You organized this event.</dd>
          </template>
        </dl>
        <a
          v-if="isGoogleCalendarLink(event.htmlLink)"
          :href="event.htmlLink"
          target="_blank"
          rel="noopener noreferrer"
          class="mt-3 inline-block text-sm font-semibold text-info underline"
          data-testid="event-google-link"
        >
          Open in Google Calendar
        </a>
      </header>

      <div
        class="mt-4 min-w-0 whitespace-pre-wrap break-words text-sm text-ink"
        data-testid="event-description"
      >
        {{ event.description }}
      </div>
      <p v-if="!event.description" class="mt-2 text-sm text-muted" data-testid="event-no-description">
        No description.
      </p>
    </Card>
  </section>
</template>
