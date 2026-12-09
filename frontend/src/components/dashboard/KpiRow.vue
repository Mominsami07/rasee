<script setup lang="ts">
/**
 * The KPI row of the Dashboard (design-tracking.md 3 R-02, image 1; R-02b): Overdue, In
 * progress, Open tasks and Free today, each a tinted KpiCard, under the label "From your data"
 * (D-014).
 *
 * Free today is the sum of the briefing's free slots ("8h", "2h 30m"); when the calendar state
 * is not ok it shows "—" instead of a number the app does not have.
 *
 * Under the row, the briefing's task lists (overdue, in progress) link every task title to its
 * edit page when the task id is known (B-009).
 */
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import KpiCard from '../../ui/KpiCard.vue'
import { NO_VALUE, formatFreeDuration, freeMinutesOf, taskLinkOf, type TaskLink } from '../../dashboard/dashboardFacts'
import type { DashboardBriefingResponse, DashboardCalendarState } from '../../services/dashboardApi'

const props = defineProps<{
  briefing: DashboardBriefingResponse | null
}>()

const counts = computed(() => props.briefing?.tasks.counts ?? null)

/**
 * The In progress tile: the count of every in-progress task. The D-014 sections are disjoint,
 * so an overdue or high-priority in-progress task is not in `sections.inProgress`; an older
 * response without `counts.inProgress` falls back to that section's length (R-08).
 */
const inProgress = computed(
  () => props.briefing?.tasks.counts.inProgress ?? props.briefing?.tasks.sections.inProgress.length ?? 0,
)

const calendarState = computed<DashboardCalendarState | null>(
  () => props.briefing?.calendar.state ?? null,
)

const freeToday = computed<string>(() => {
  const calendar = props.briefing?.calendar
  if (!calendar || calendar.state !== 'ok') {
    return NO_VALUE
  }
  return formatFreeDuration(freeMinutesOf(calendar.freeSlots))
})

const freeHint = computed(() =>
  calendarState.value === 'ok' ? 'Free slots in working hours' : 'Calendar not readable',
)

/**
 * The in-progress tasks of the link line: the backend's complete list, or the section of an
 * older response that does not send it.
 */
const inProgressLinks = computed<TaskLink[]>(() => {
  const tasks = props.briefing?.tasks
  if (!tasks) {
    return []
  }
  return (tasks.inProgressTasks ?? tasks.sections.inProgress).map(taskLinkOf)
})

/** The briefing's task lists with the ones that have something in them. */
const taskLists = computed<{ key: string; label: string; links: TaskLink[] }[]>(() => {
  const sections = props.briefing?.tasks.sections
  if (!sections) {
    return []
  }
  return [
    { key: 'overdue', label: 'Overdue', links: sections.overdue.map(taskLinkOf) },
    { key: 'in-progress', label: 'In progress', links: inProgressLinks.value },
  ].filter((list) => list.links.length > 0)
})
</script>

<template>
  <section aria-labelledby="kpi-heading" data-testid="kpi-row">
    <h2
      id="kpi-heading"
      class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted"
      data-testid="kpi-label"
    >
      From your data
    </h2>

    <div class="mt-2 grid grid-cols-2 gap-3 xl:grid-cols-4">
      <KpiCard
        label="Overdue"
        :value="counts?.overdue ?? NO_VALUE"
        tone="danger"
        data-testid="kpi-overdue"
      />
      <KpiCard
        label="In progress"
        :value="briefing ? inProgress : NO_VALUE"
        tone="success"
        data-testid="kpi-in-progress"
      />
      <KpiCard
        label="Open tasks"
        :value="counts?.open ?? NO_VALUE"
        tone="primary"
        data-testid="kpi-open"
      />
      <KpiCard
        label="Free today"
        :value="freeToday"
        :hint="freeHint"
        tone="warning"
        data-testid="kpi-free"
      />
    </div>

    <ul v-if="taskLists.length > 0" class="mt-2 space-y-1" data-testid="kpi-facts">
      <li
        v-for="list in taskLists"
        :key="list.key"
        class="flex min-w-0 flex-wrap items-baseline gap-x-2 text-xs text-muted"
        :data-testid="`kpi-fact-${list.key}`"
      >
        <span class="font-semibold">{{ list.label }}:</span>
        <span
          v-for="(link, index) in list.links"
          :key="`${link.id}-${index}`"
          class="inline-flex min-w-0 items-baseline gap-2"
        >
          <RouterLink
            v-if="link.to"
            :to="link.to"
            class="min-w-0 truncate text-ink underline-offset-2 hover:underline focus-visible:underline focus-visible:outline-none"
            :data-testid="`kpi-fact-link-${list.key}-${index}`"
          >
            {{ link.title }}
          </RouterLink>
          <span
            v-else
            class="min-w-0 truncate text-ink"
            :data-testid="`kpi-fact-link-${list.key}-${index}`"
          >
            {{ link.title }}
          </span>
        </span>
      </li>
    </ul>
  </section>
</template>
