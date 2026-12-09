<script setup lang="ts">
/**
 * The calendar at `/calendar` (design-tracking.md R-04, image 5): a day or a week as a time
 * grid, with the conflicts of the loaded range.
 *
 * The URL query is the single source of truth (`view=day|week&date=yyyy-MM-dd`): every control
 * writes to it and the view loads from it, so reload, deep links and back/forward restore the
 * same window. Week navigation stays on Mondays (the API refuses any other start).
 *
 * The header shows the range, Google connection, the proposals (with the proposed count) and
 * the "New event" form, which only stores a *proposal*: nothing reaches Google Calendar here.
 * The toolbar holds the Day|Week switch, the date stepper and the conflict badge (it focuses
 * the first conflicting chip). Every state is kept: loading, not connected, permission
 * missing, demo mode, errors and an empty day.
 *
 * Every event text (summary, location) is untrusted data: it is rendered with interpolation
 * only, never as HTML, and nothing in it is turned into a link.
 */
import { computed, onMounted, ref, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import { Plus, TriangleAlert } from 'lucide-vue-next'
import { useCalendarStore } from '../../stores/calendar'
import { isCalendarPermissionMissing } from '../../services/calendarApi'
import EventProposalForm from '../../components/calendar/EventProposalForm.vue'
import TimeGrid from '../../components/calendar/TimeGrid.vue'
import BaseButton from '../../ui/BaseButton.vue'
import SegmentedControl from '../../ui/SegmentedControl.vue'
import DateStepper from '../../ui/DateStepper.vue'
import EmptyState from '../../ui/EmptyState.vue'
import Pill from '../../ui/Pill.vue'
import {
  addDays,
  dateInZone,
  formatDayLabel,
  formatZoneName,
  mondayOf,
  monthYearLabel,
  type DateKey,
} from '../../calendar/calendarView'
import {
  busyOverlaps,
  calendarGrid,
  conflictBadgeText,
  firstConflictEventId,
  gridDates,
} from '../../calendar/calendarGrid'

const props = withDefaults(defineProps<{ now?: Date }>(), { now: undefined })

const route = useRoute()
const router = useRouter()
const store = useCalendarStore()
const { currentView, viewLoading, viewError, isFake, timeZone, proposals } = storeToRefs(store)

/** True while the "New event" proposal form is open. */
const showNewEvent = ref(false)

/** The grid component, so the conflict badge can focus a chip. */
const grid = ref<InstanceType<typeof TimeGrid> | null>(null)

const VIEW_OPTIONS = [
  { value: 'day', label: 'Day' },
  { value: 'week', label: 'Week' },
]

function onProposalCreated(id: string): void {
  showNewEvent.value = false
  void router.push(`/calendar/proposals/${id}`)
}

function queryValue(key: string): string | null {
  const raw = route.query[key]
  const value = Array.isArray(raw) ? raw.find((entry) => typeof entry === 'string') : raw
  return typeof value === 'string' && value !== '' ? value : null
}

const mode = computed<'day' | 'week'>(() => (queryValue('view') === 'week' ? 'week' : 'day'))
const requestedDate = computed(() => queryValue('date'))

/** The date of the shown window: the URL, or the window's own first day in the API's zone. */
const currentDate = computed(() => {
  if (requestedDate.value) {
    return requestedDate.value
  }
  const from = currentView.value?.from
  const zone = timeZone.value
  return from && zone ? dateInZone(from, zone) : null
})

/** Today in the calendar's zone, read from "now" (null when no zone is known yet). */
const today = computed<DateKey | null>(() => {
  if (!timeZone.value) {
    return null
  }
  return dateInZone((props.now ?? new Date()).toISOString(), timeZone.value)
})

const permissionMissing = computed(
  () => viewError.value !== null && isCalendarPermissionMissing(viewError.value),
)

const unavailable = computed(
  () => viewError.value !== null && !permissionMissing.value && viewError.value.status === 503,
)

/** A 409 that is not the missing scope: Google is not connected (or needs a reconnect). */
const notConnected = computed(
  () =>
    viewError.value !== null &&
    !permissionMissing.value &&
    !unavailable.value &&
    viewError.value.status === 409,
)

const zoneLabel = computed(() => {
  const from = currentView.value?.from
  const zone = timeZone.value
  return from && zone ? formatZoneName(from, zone) : ''
})

const events = computed(() => currentView.value?.events ?? [])

/** The days of the grid: the seven of the week response, or the shown day. */
const dates = computed<DateKey[]>(() => {
  const date = currentDate.value
  if (!date) {
    return []
  }
  // The week comes from the response's `from` (never the browser zone) when it is there.
  const from = mode.value === 'week' ? (currentView.value?.from ?? null) : null
  return gridDates(mode.value, date, from, timeZone.value ?? 'UTC')
})

/** The whole grid: axis, columns, all-day lane and packed chips. */
const gridModel = computed(() =>
  calendarGrid(events.value, dates.value, timeZone.value ?? 'UTC', mode.value),
)

/** The first line of the header: the week range, or the day. */
const rangeLabel = computed(() => {
  if (mode.value === 'week' && dates.value.length === 7) {
    const first = dates.value[0]
    const last = dates.value[6]
    const day = Number(last.slice(8, 10))
    return `${Number(first.slice(8, 10))} – ${day} ${monthYearLabel(first)}`
  }
  const date = currentDate.value
  return date ? formatDayLabel(date) : 'Today'
})

const zoneSuffix = computed(() => {
  const zone = timeZone.value
  if (!zone) {
    return ''
  }
  return zoneLabel.value ? `${zone} · ${zoneLabel.value}` : zone
})

/** The overlapping busy events of the loaded range (the conflict badge). */
const overlaps = computed(() => busyOverlaps(events.value))
const conflictText = computed(() => conflictBadgeText(overlaps.value.length, mode.value))

/** The proposed proposals, for the badge (nothing while loading or after a failure). */
const proposedCount = computed(() =>
  proposals.value.filter((proposal) => proposal.status === 'proposed').length,
)
const showProposedBadge = computed(
  () => !store.proposalsError && !store.proposalsLoading && proposedCount.value > 0,
)

/** The empty state: the grid is shown, but nothing falls in the window. */
const emptyRange = computed(
  () => !viewLoading.value && currentView.value !== null && dates.value.length > 0 &&
    gridModel.value.columns.every((column) => column.allDay.length === 0 && column.chips.length === 0),
)

function setQuery(next: { view?: 'day' | 'week'; date?: string | null }): void {
  const query: Record<string, string> = { view: next.view ?? mode.value }
  const date = next.date === undefined ? requestedDate.value : next.date
  if (date) {
    query.date = date
  }
  void router.push({ query })
}

function switchView(next: 'day' | 'week'): void {
  if (next === mode.value) {
    return
  }
  // A week always starts on a Monday; keep the shown day inside it.
  const date = currentDate.value
  setQuery({ view: next, date: next === 'week' && date ? mondayOf(date) : date })
}

function onModeChange(value: string): void {
  switchView(value === 'week' ? 'week' : 'day')
}

function step(days: number): void {
  const date = currentDate.value
  if (!date) {
    return
  }
  setQuery({ date: addDays(date, days) })
}

function todayButton(): void {
  // No date: the API resolves "today" / "this week" in the calendar's zone.
  setQuery({ date: null })
}

function retry(): void {
  void store.reloadView()
}

/** The stepper's label: the shown day (or the start of the week). */
const stepperLabel = computed(() => {
  const date = currentDate.value
  if (!date) {
    return 'Today'
  }
  return new Intl.DateTimeFormat('en-GB', { timeZone: 'UTC', day: 'numeric', month: 'short' }).format(
    new Date(`${date}T12:00:00Z`),
  )
})

/** The chip of the first conflict, focused by the badge. */
function focusFirstConflict(): void {
  const id = firstConflictEventId(overlaps.value)
  if (id) {
    grid.value?.focusChip(id)
  }
}

watch(
  () => [mode.value, requestedDate.value],
  () => {
    void store.loadView(mode.value, requestedDate.value)
  },
  { immediate: true },
)

onMounted(() => {
  // The proposals badge is a count of the proposed ones: one request, its failure hides it.
  void store.loadProposals('proposed')
})
</script>

<template>
  <section aria-labelledby="calendar-heading" class="min-w-0" data-testid="calendar-page">
    <!-- Header: title, range + zone, actions. -->
    <div class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1 id="calendar-heading" class="font-display text-[32px] leading-[38px] text-ink">
          Calendar
        </h1>
        <p class="mt-1 text-sm font-medium text-muted" data-testid="calendar-window">
          <span>{{ rangeLabel }}</span><span v-if="zoneSuffix" data-testid="calendar-zone"> · {{ zoneSuffix }}</span>
        </p>
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <BaseButton to="/settings/google" variant="secondary" size="sm" data-testid="google-settings-link">
          Google connection
        </BaseButton>
        <BaseButton to="/calendar/proposals" variant="secondary" size="sm" data-testid="proposals-link">
          Event proposals
          <Pill v-if="showProposedBadge" tone="primary" data-testid="proposals-badge">
            {{ proposedCount }}
          </Pill>
        </BaseButton>
        <BaseButton size="sm" data-testid="new-event-open" @click="showNewEvent = !showNewEvent">
          <Plus :size="14" aria-hidden="true" />
          New event
        </BaseButton>
      </div>
    </div>

    <p
      v-if="isFake"
      class="mt-3 rounded-lg border border-line bg-surface-2 px-3 py-2 text-sm text-ink"
      data-testid="fake-banner"
    >
      Demo calendar: synthetic events
    </p>

    <div
      v-if="permissionMissing"
      class="mt-3 rounded-lg border border-warning bg-warning-soft p-3 text-sm text-warning"
      data-testid="permission-banner"
    >
      <p>Calendar is not allowed yet. Reconnect Google to allow it.</p>
      <RouterLink to="/settings/google" class="mt-1 inline-block font-medium underline" data-testid="permission-settings-link">
        Open the Google connection
      </RouterLink>
    </div>

    <div
      v-else-if="notConnected"
      class="mt-3 rounded-lg border border-warning bg-warning-soft p-3 text-sm text-warning"
      data-testid="not-connected-banner"
    >
      <p>{{ viewError?.message ?? 'Google is not connected.' }}</p>
      <RouterLink to="/settings/google" class="mt-1 inline-block font-medium underline" data-testid="not-connected-settings-link">
        Connect Google
      </RouterLink>
    </div>

    <div
      v-else-if="unavailable"
      class="mt-3 rounded-lg border border-danger bg-danger-soft p-3 text-sm text-danger"
      data-testid="unavailable-banner"
    >
      <p>{{ viewError?.message ?? 'Calendar is unavailable.' }}</p>
      <BaseButton variant="secondary" size="sm" class="mt-2" data-testid="unavailable-retry" @click="retry">
        Retry
      </BaseButton>
    </div>

    <div
      v-else-if="viewError"
      class="mt-3 rounded-lg border border-danger bg-danger-soft p-3 text-sm text-danger"
      role="alert"
      data-testid="calendar-error"
    >
      <p>{{ viewError.message }}</p>
      <BaseButton variant="secondary" size="sm" class="mt-2" data-testid="calendar-retry" @click="retry">
        Retry
      </BaseButton>
    </div>

    <!-- Toolbar: Day|Week, the date stepper, the conflict badge. -->
    <div class="mt-4 flex flex-wrap items-center gap-2" data-testid="calendar-toolbar">
      <SegmentedControl
        :options="VIEW_OPTIONS"
        :model-value="mode"
        label="Calendar view"
        size="sm"
        tone="inverse"
        data-testid="view-switch"
        @update:model-value="onModeChange"
      />
      <DateStepper :date="stepperLabel" @previous="step(mode === 'week' ? -7 : -1)" @next="step(mode === 'week' ? 7 : 1)" @today="todayButton" />
      <button
        v-if="conflictText"
        type="button"
        class="inline-flex h-8 items-center gap-1 rounded-pill bg-warning-soft px-3 text-[13px] font-semibold text-warning transition-colors duration-150 ease-out hover:bg-warning-soft/80 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus"
        data-testid="conflict-badge"
        @click="focusFirstConflict"
      >
        <TriangleAlert :size="14" aria-hidden="true" />
        {{ conflictText.replace(/^⚠\s*/, '') }}
      </button>
    </div>

    <p v-if="viewLoading" class="mt-4 text-sm text-muted" role="status" data-testid="calendar-loading">
      Loading the calendar…
    </p>

    <template v-else-if="currentView">
      <TimeGrid
        v-if="dates.length > 0"
        ref="grid"
        class="mt-4"
        :columns="gridModel.columns"
        :axis="gridModel.axis"
        :hours="gridModel.hours"
        :height="gridModel.height"
        :time-zone="timeZone ?? 'UTC'"
        :today="today"
        :mode="mode"
      />

      <EmptyState
        v-if="emptyRange"
        class="mt-4"
        :title="mode === 'week' ? 'No events this week' : 'No events on this day'"
        :description="
          mode === 'week'
            ? 'The week grid is empty: create an event proposal to fill it.'
            : 'The day grid is empty: create an event proposal to fill it.'
        "
        data-testid="day-empty"
      >
        <BaseButton size="sm" @click="showNewEvent = true">+ New event</BaseButton>
      </EmptyState>
    </template>

    <p v-else-if="!viewError" class="mt-4 text-sm text-muted">No calendar was loaded.</p>

    <EventProposalForm
      v-if="showNewEvent"
      :time-zone="timeZone ?? 'UTC'"
      :default-date="currentDate"
      @created="onProposalCreated"
      @close="showNewEvent = false"
    />
  </section>
</template>
