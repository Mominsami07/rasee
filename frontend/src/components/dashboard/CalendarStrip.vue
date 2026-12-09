<script setup lang="ts">
/**
 * The calendar strip of the Dashboard (design-tracking.md 3 R-02, image 1):
 *
 * - a horizontal bar over the working day: free slots in success-soft, busy intervals in the
 *   accent (primary), with the window widened to hold an interval that starts earlier or ends
 *   later than the working day (e.g. 23:00-01:00);
 * - the interval labels ("Free 09:00–17:00", "Busy 23:00–01:00");
 * - the event list ("23:00 · Late deployment");
 * - the calendar-state notes of S5-03 when the state is not ok (not connected with the link to
 *   the settings, permission missing, unavailable).
 *
 * Everything comes from the briefing: no event text is interpreted.
 */
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import Card from '../../ui/Card.vue'
import { eventTitle, formatTimeRange } from '../../calendar/calendarView'
import {
  clockText,
  segmentStyle,
  stripSegments,
  stripWindow,
} from '../../dashboard/dashboardFacts'
import type { DashboardBriefingResponse, TimeInterval } from '../../services/dashboardApi'

const props = defineProps<{
  briefing: DashboardBriefingResponse | null
}>()

const timeZone = computed(() => props.briefing?.timeZone ?? 'UTC')

const state = computed(() => props.briefing?.calendar.state ?? null)

const busy = computed<TimeInterval[]>(() => props.briefing?.calendar.busy ?? [])

const free = computed<TimeInterval[]>(() => props.briefing?.calendar.freeSlots ?? [])

const events = computed(() => props.briefing?.calendar.events ?? [])

const window = computed(() => stripWindow(busy.value, free.value))

const segments = computed(() =>
  stripSegments(busy.value, free.value).map((segment) => ({
    ...segment,
    style: segmentStyle(segment, window.value),
    label: `${segment.kind === 'free' ? 'Free' : 'Busy'} ${clockText(segment.start)}–${clockText(segment.end)}`,
  })),
)

const windowLabel = computed(() => `${clockText(window.value.start)}–${clockText(window.value.end)}`)

function eventTime(event: { start: string; end: string; allDay: boolean }): string {
  return event.allDay ? 'All day' : formatTimeRange(event.start, event.end, timeZone.value)
}
</script>

<template>
  <section aria-labelledby="calendar-strip-heading" data-testid="calendar-strip">
    <Card padding="md">
      <div class="flex flex-wrap items-baseline justify-between gap-2">
        <h2
          id="calendar-strip-heading"
          class="font-display text-lg font-bold tracking-[-0.01em] text-ink"
        >
          Calendar
        </h2>
        <p class="font-mono text-xs text-muted" data-testid="strip-window">{{ windowLabel }}</p>
      </div>

      <template v-if="state === 'ok'">
        <div
          class="relative mt-3 h-4 overflow-hidden rounded-pill bg-surface-2"
          role="img"
          :aria-label="`Free and busy time from ${windowLabel}`"
          data-testid="strip-bar"
        >
          <span
            v-for="(segment, index) in segments"
            :key="`${segment.kind}-${segment.start}-${index}`"
            class="absolute inset-y-0"
            :class="segment.kind === 'free' ? 'bg-success-soft' : 'bg-primary'"
            :style="segment.style"
            :data-testid="`strip-segment-${segment.kind}-${index}`"
            :data-kind="segment.kind"
          />
        </div>

        <ul class="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs font-medium text-muted">
          <li
            v-for="(segment, index) in segments"
            :key="`label-${segment.kind}-${segment.start}-${index}`"
            class="flex items-center gap-1.5"
            :data-testid="`strip-label-${index}`"
          >
            <span
              class="inline-block h-2 w-2 rounded-pill"
              :class="segment.kind === 'free' ? 'bg-success' : 'bg-primary'"
              aria-hidden="true"
            />
            {{ segment.label }}
          </li>
          <li v-if="segments.length === 0" class="text-muted" data-testid="strip-empty">
            No free or busy time recorded.
          </li>
        </ul>

        <ul v-if="events.length > 0" class="mt-4 space-y-1.5" data-testid="calendar-events">
          <li
            v-for="event in events"
            :key="event.id"
            class="flex min-w-0 items-baseline gap-2 text-sm"
          >
            <span class="shrink-0 font-mono text-xs text-muted">{{ eventTime(event) }}</span>
            <span class="text-muted" aria-hidden="true">·</span>
            <span class="min-w-0 break-words text-ink">{{ eventTitle(event) }}</span>
          </li>
        </ul>
        <p v-else class="mt-4 text-sm text-muted" data-testid="calendar-events-empty">
          No events on this day.
        </p>

        <p class="mt-2 text-xs text-muted" data-testid="calendar-all-day">
          All-day events: {{ briefing?.calendar.allDayEventCount ?? 0 }}
        </p>
      </template>

      <p
        v-else-if="state === 'notConnected'"
        class="mt-3 text-sm text-ink"
        data-testid="calendar-not-connected"
      >
        Google is not connected.
        <RouterLink to="/settings/google" class="font-semibold text-primary hover:underline">
          Connect Google
        </RouterLink>
      </p>
      <p
        v-else-if="state === 'permissionMissing'"
        class="mt-3 text-sm text-ink"
        data-testid="calendar-permission-missing"
      >
        Calendar is not allowed yet.
        <RouterLink to="/settings/google" class="font-semibold text-primary hover:underline">
          Reconnect Google
        </RouterLink>
      </p>
      <p
        v-else-if="state === 'unavailable'"
        class="mt-3 text-sm text-ink"
        data-testid="calendar-unavailable"
      >
        Calendar could not be read right now.
      </p>
    </Card>
  </section>
</template>
