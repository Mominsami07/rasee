<script setup lang="ts">
/**
 * The time grid of the Calendar page (design-tracking.md R-04, image 5; R-07b): seven columns
 * Mon-Sun for a week, one column for a day.
 *
 * - The header of a column is the weekday and the date number; today's number sits in a
 *   filled primary circle.
 * - The all-day lane is on top (one row per column).
 * - The hour axis comes from the grid layout (08:00-18:00 widened to the events; the
 *   continuation of an event that started the day before does not widen its start), and every
 *   chip is positioned by its clipped start and end (see calendarGrid.ts).
 * - The body has a fixed height (calc(100vh - 260px), at least 480px) and scrolls vertically.
 *   The content has an 8px top inset, so the first hour line and its label (centred on the
 *   line) are inside the visible area even when the axis starts at the scroll target and
 *   scrollTop is 0. On load it is scrolled so 08:00 (or the first timed event of the range, if
 *   earlier) sits a few pixels below the top.
 * - A week column shows at most 2 lanes; a wider cluster ends with a "+N" chip that links to
 *   the day view of that date. The day view (one wide column) shows up to 4 lanes.
 *
 * Below 1024px the week keeps its seven columns and scrolls horizontally (owner decision:
 * desktop-first). The event titles are data: EventChip interpolates them.
 */
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import EventChip from './EventChip.vue'
import { dayHeading, eventTitle } from '../../calendar/calendarView'
import {
  DEFAULT_AXIS_START,
  clockText,
  isToday,
  type GridAxis,
  type GridColumn,
} from '../../calendar/calendarGrid'

const props = withDefaults(
  defineProps<{
    columns: GridColumn[]
    axis: GridAxis
    hours: number[]
    /** The height of the axis area, in px. */
    height: number
    timeZone: string
    /** Today's date (`yyyy-MM-dd`), for the circle; null when unknown. */
    today?: string | null
    mode?: 'day' | 'week'
  }>(),
  { today: null, mode: 'week' },
)

const root = ref<HTMLElement | null>(null)
/** The scrolling body (its scrollTop is set on load). */
const body = ref<HTMLElement | null>(null)

/**
 * Scrolls to and focuses the chip of an event (the conflict badge's click). The chip is a
 * link, so focusing it is enough for the keyboard to continue from there.
 */
function focusChip(eventId: string): boolean {
  const elements = root.value?.querySelectorAll<HTMLElement>('[data-event-id]') ?? []
  const element = Array.from(elements).find((candidate) => candidate.dataset.eventId === eventId) ?? null
  element?.scrollIntoView?.({ block: 'nearest' })
  element?.focus()
  return element !== null
}

/**
 * The minute the body scrolls to on load: 08:00, or the first timed event of the range when
 * it starts earlier (never a continuation: it is clipped at the axis top).
 */
function scrollTargetMinute(): number {
  let first = DEFAULT_AXIS_START
  for (const column of props.columns) {
    for (const chip of column.chips) {
      if (!chip.continuation) {
        first = Math.min(first, chip.start)
      }
    }
  }
  return Math.max(props.axis.start, first)
}

/** A small gap above the scroll target, so the hour label (centred on the line) stays whole. */
const SCROLL_LEAD_PX = 8

/**
 * The top inset of the grid content: the first hour line and its label (centred on the line)
 * stay inside the visible area even when the axis starts at the scroll target (scrollTop 0).
 */
const TOP_INSET_PX = 8

/** The height of the axis content: the axis plus the top inset. */
const contentHeight = computed(() => props.height + TOP_INSET_PX)

/** A chip moved down by the inset, so it keeps its exact offset from the hour lines. */
function insetChip<T extends { top: number }>(chip: T): T {
  return { ...chip, top: chip.top + TOP_INSET_PX }
}

/**
 * The scrollTop that puts the scroll target just below the top of the body: its offset in the
 * axis plus the inset, minus the lead, never below 0 (0 when the axis starts at the target:
 * the inset already shows the label whole).
 */
function scrollOffset(): number {
  return Math.max(0, scrollTargetMinute() - props.axis.start + TOP_INSET_PX - SCROLL_LEAD_PX)
}

/** Puts the scroll target a few pixels below the top of the body. */
function scrollToStart(): void {
  const element = body.value
  if (!element) {
    return
  }
  element.scrollTop = scrollOffset()
}

onMounted(() => {
  scrollToStart()
  void nextTick(scrollToStart)
})

// A new window or a reloaded grid starts at the same place again.
watch(
  () => [props.columns, props.axis.start],
  () => {
    void nextTick(scrollToStart)
  },
)

defineExpose({ focusChip, scrollToStart, body })
</script>

<template>
  <div
    ref="root"
    class="overflow-x-auto rounded-xl border border-line bg-surface shadow-card"
    data-testid="time-grid"
    :data-mode="mode"
  >
    <div :class="mode === 'week' ? 'min-w-[860px]' : 'min-w-0'">
      <!-- Column headers: weekday + date number (today circled). -->
      <div class="flex border-b border-line">
        <div class="w-14 shrink-0" aria-hidden="true" />
        <div
          v-for="column in columns"
          :key="`head-${column.date}`"
          class="min-w-0 flex-1 border-l border-line px-2 py-2 text-center"
          data-testid="grid-column-header"
        >
          <p class="text-[11px] font-bold uppercase tracking-[0.06em] text-muted">
            {{ dayHeading(column.date).weekday }}
          </p>
          <p class="mt-0.5">
            <span
              class="inline-flex h-6 min-w-6 items-center justify-center rounded-pill px-1 font-mono text-[13px] font-semibold"
              :class="isToday(column.date, today) ? 'bg-primary text-on-primary' : 'text-ink'"
              :data-testid="`grid-day-${column.date}`"
              :data-today="isToday(column.date, today) ? 'true' : 'false'"
            >
              {{ dayHeading(column.date).day }}
            </span>
          </p>
        </div>
      </div>

      <!-- All-day lane. -->
      <div class="flex border-b border-line bg-surface-2/60">
        <div class="w-14 shrink-0 py-1 pr-2 text-right text-[10px] font-semibold text-muted">
          All day
        </div>
        <div
          v-for="column in columns"
          :key="`allday-${column.date}`"
          class="min-w-0 flex-1 space-y-1 border-l border-line p-1"
          data-testid="all-day-lane"
        >
          <p
            v-for="event in column.allDay"
            :key="event.id"
            class="truncate rounded-sm bg-primary-soft px-1.5 py-0.5 text-[11px] font-semibold text-ink"
            :title="eventTitle(event)"
            :data-testid="`all-day-${event.id}`"
          >
            {{ eventTitle(event) }}
          </p>
        </div>
      </div>

      <!-- The axis and the chips of every column: a fixed-height scrolling body. -->
      <div
        ref="body"
        class="flex overflow-y-auto"
        :style="{ height: 'calc(100vh - 260px)', minHeight: '480px' }"
        data-testid="grid-body"
      >
        <div class="relative w-14 shrink-0" :style="{ height: `${contentHeight}px` }" aria-hidden="true">
          <div
            v-for="minute in hours"
            :key="minute"
            class="absolute right-2 -translate-y-1/2 font-mono text-[10px] text-muted"
            :style="{ top: `${minute - axis.start + TOP_INSET_PX}px` }"
            data-testid="hour-label"
          >
            {{ clockText(minute) }}
          </div>
        </div>

        <div
          v-for="column in columns"
          :key="`col-${column.date}`"
          class="relative min-w-0 flex-1 border-l border-line"
          :style="{ height: `${contentHeight}px` }"
          :data-testid="`grid-column-${column.date}`"
        >
          <div
            v-for="minute in hours"
            :key="`line-${minute}`"
            class="absolute inset-x-0 border-t border-line/70"
            :style="{ top: `${minute - axis.start + TOP_INSET_PX}px` }"
            aria-hidden="true"
          />
          <EventChip
            v-for="chip in column.chips"
            :key="`${chip.date}-${chip.event.id}`"
            :chip="insetChip(chip)"
            :time-zone="timeZone"
          />
          <!-- The events a week column could not show: "+N" opens the day view. -->
          <RouterLink
            v-for="chip in column.more"
            :key="`more-${column.date}-${chip.start}`"
            :to="chip.to"
            class="absolute z-10 flex min-h-[22px] min-w-0 items-center justify-center overflow-hidden rounded-md border border-line bg-surface-2 px-1 text-[11px] font-semibold text-muted transition-colors duration-150 ease-out hover:border-primary hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-focus"
            :style="{
              top: `${chip.top + TOP_INSET_PX}px`,
              height: `${chip.height}px`,
              left: chip.left,
              width: chip.width,
            }"
            :aria-label="chip.label"
            :title="chip.label"
            :data-testid="`more-${column.date}-${chip.start}`"
          >
            +{{ chip.hidden }}
          </RouterLink>
        </div>
      </div>
    </div>
  </div>
</template>
