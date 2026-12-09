<script setup lang="ts">
/**
 * One event of the calendar grid (design-tracking.md R-04, image 5; R-07b): a tinted chip with
 * a 3px left accent border and the title; the time range is added when the chip is at least
 * 40px high (two lines fit).
 *
 * - a free (transparent) event is dashed with no fill;
 * - a declined event is struck through and muted;
 * - a conflicting event shows a small warning mark;
 * - the continuation of an event that started on a previous day (clipped at the axis top) is
 *   marked with a small "↑", and its aria-label/title carries the full time range.
 *
 * The chip is a RouterLink to the existing event view, so it is keyboard focusable; its
 * aria-label is `<title>, <time range>`. The title is untrusted data: interpolated only.
 */
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import { TriangleAlert } from 'lucide-vue-next'
import { eventTitle, formatTimeRange } from '../../calendar/calendarView'
import type { GridChip } from '../../calendar/calendarGrid'

const props = defineProps<{
  chip: GridChip
  timeZone: string
}>()

const title = computed(() => eventTitle(props.chip.event))
const timeRange = computed(() =>
  formatTimeRange(props.chip.event.start, props.chip.event.end, props.timeZone),
)
/** The full range, even when the chip is cut off at the axis top (the "↑" case). */
const ariaLabel = computed(() =>
  props.chip.continuation
    ? `${title.value}, ${timeRange.value} (continued from the previous day)`
    : `${title.value}, ${timeRange.value}`,
)
const hasConflict = computed(() => props.chip.event.conflictIds.length > 0)

/** The visual state of the chip, as static classes (the token guard bans raw colours). */
const stateClasses = computed(() => {
  if (props.chip.free) {
    return 'border border-dashed border-line bg-transparent'
  }
  return 'border border-line border-l-[3px] border-l-primary bg-primary-soft'
})
</script>

<template>
  <RouterLink
    :to="`/calendar/events/${chip.event.id}`"
    class="absolute z-10 min-h-[22px] min-w-0 overflow-hidden rounded-md px-1.5 py-0.5 text-[11px] leading-tight text-ink transition-colors duration-150 ease-out hover:border-primary focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-focus"
    :class="[stateClasses, chip.declined ? 'text-muted line-through opacity-70' : '']"
    :style="{
      top: `${chip.top}px`,
      height: `${chip.height}px`,
      left: chip.left,
      width: chip.width,
    }"
    :aria-label="ariaLabel"
    :title="ariaLabel"
    :data-testid="`chip-${chip.event.id}`"
    :data-event-id="chip.event.id"
    :data-free="chip.free ? 'true' : 'false'"
    :data-declined="chip.declined ? 'true' : 'false'"
    :data-continuation="chip.continuation ? 'true' : 'false'"
  >
    <span class="flex items-center gap-1">
      <span
        v-if="chip.continuation"
        class="shrink-0 font-semibold text-muted"
        aria-hidden="true"
        data-testid="continuation-mark"
      >↑</span>
      <span class="min-w-0 truncate font-semibold">{{ title }}</span>
      <TriangleAlert
        v-if="hasConflict"
        :size="11"
        aria-hidden="true"
        class="shrink-0 text-warning"
        data-testid="conflict-mark"
      />
    </span>
    <span
      v-if="chip.showTime"
      class="mt-0.5 block truncate font-mono text-[10px] text-muted"
      data-testid="chip-time"
    >
      {{ timeRange }}
    </span>
  </RouterLink>
</template>
