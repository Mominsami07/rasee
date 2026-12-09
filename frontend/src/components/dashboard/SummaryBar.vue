<script setup lang="ts">
/**
 * The summary bar (design-tracking.md 3 R-02, image 1): the inverse surface with Completed,
 * Created, Overdue (the accent number), and the calendar's events and busy time.
 *
 * The numbers come from `GET /api/dashboard/summary`: nothing is counted in the browser. When
 * the calendar state is not ok, events and busy time show the state note instead of a 0 that
 * would read as "nothing happened".
 */
import { computed } from 'vue'
import Card from '../../ui/Card.vue'
import { busyText, calendarStateNote } from '../../dashboard/dashboardFacts'
import type { DashboardSummaryResponse } from '../../services/dashboardApi'

const props = defineProps<{
  summary: DashboardSummaryResponse | null
  loading: boolean
}>()

const calendar = computed(() => props.summary?.calendar ?? null)

const calendarText = computed(() => {
  const current = calendar.value
  if (!current) {
    return '—'
  }
  if (current.state !== 'ok') {
    return calendarStateNote(current.state) ?? 'Calendar not readable.'
  }
  const events = `${current.eventCount} event${current.eventCount === 1 ? '' : 's'}`
  return `${events} · ${busyText(current.busyMinutes)} busy`
})

const entries = computed(() => [
  { key: 'completed', label: 'Completed', value: props.summary?.completed.length ?? null, accent: false },
  { key: 'created', label: 'Created', value: props.summary?.created.length ?? null, accent: false },
  { key: 'overdue', label: 'Overdue', value: props.summary?.stillOverdue.length ?? null, accent: true },
])
</script>

<template>
  <section aria-labelledby="summary-heading" data-testid="summary-section">
    <Card variant="inverse" padding="md">
      <div class="flex flex-wrap items-baseline justify-between gap-2">
        <h2
          id="summary-heading"
          class="font-display text-lg font-bold tracking-[-0.01em] text-on-inverse"
        >
          Summary
        </h2>
        <p v-if="loading && !summary" class="text-xs text-on-inverse/70" data-testid="summary-loading">
          Loading the summary…
        </p>
      </div>

      <dl class="mt-3 grid grid-cols-2 gap-4 sm:grid-cols-4" data-testid="summary">
        <div v-for="entry in entries" :key="entry.key">
          <dt class="text-[11px] font-bold uppercase tracking-[0.06em] text-on-inverse/70">
            {{ entry.label }}
          </dt>
          <dd
            class="mt-1 font-mono text-2xl font-extrabold"
            :class="entry.accent ? 'text-warning' : 'text-on-inverse'"
            :data-testid="`summary-${entry.key}`"
          >
            {{ entry.value ?? '—' }}
          </dd>
        </div>

        <div class="col-span-2">
          <dt class="text-[11px] font-bold uppercase tracking-[0.06em] text-on-inverse/70">
            Calendar
          </dt>
          <dd class="mt-1 text-sm font-semibold text-on-inverse" data-testid="summary-calendar">
            {{ calendarText }}
          </dd>
        </div>
      </dl>

      <p
        v-if="summary && summary.completed.length > 0"
        class="mt-3 text-xs text-on-inverse/70"
        data-testid="summary-completed-titles"
      >
        Done: {{ summary.completed.map((item) => item.title).join(', ') }}
      </p>
    </Card>
  </section>
</template>
