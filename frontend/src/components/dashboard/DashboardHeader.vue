<script setup lang="ts">
/**
 * The Dashboard page header (design-tracking.md 3 R-02, images 1 and 2):
 *
 * - the date line in the accent colour ("Wednesday, 9 December 2026");
 * - the greeting "Good morning, <name>." from the profile (no comma without a name);
 * - a one-line fact sentence built from the briefing numbers only (never AI text);
 * - the DateStepper `‹ Today ›` slot, bound to the URL by the view.
 *
 * The greeting is the only display heading: `font-display` is Fraunces in the Dark theme and
 * Manrope 800 in the others (design-tracking.md 4.2).
 */
import { computed } from 'vue'
import { formatDayLabel } from '../../calendar/calendarView'
import { factSentence, greetingFor } from '../../dashboard/dashboardFacts'

const props = withDefaults(
  defineProps<{
    /** The shown date, `yyyy-MM-dd`. */
    date: string
    name: string
    overdue: number
    /** Total free minutes today, or null when the calendar is not readable. */
    freeToday: number | null
    /** The instant the greeting is for (the view passes a fixed one in tests). */
    now?: Date
  }>(),
  { now: () => new Date() },
)

const dateLine = computed(() => formatDayLabel(props.date))

const facts = computed(() => factSentence(props.overdue, props.freeToday))

/** "Good morning, Alex." / "Good morning." (the profile name, trimmed). */
const greeting = computed(() => greetingFor(props.now, props.name))
</script>

<template>
  <header class="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between" data-testid="dashboard-header">
    <div class="min-w-0">
      <p class="text-[13px] font-semibold tracking-[0.02em] text-primary" data-testid="header-date">
        {{ dateLine }}
      </p>
      <h1
        id="dashboard-heading"
        class="mt-1 font-display text-[34px] leading-10 font-extrabold tracking-[-0.02em] text-ink"
        data-testid="header-greeting"
      >
        {{ greeting }}
      </h1>
      <p class="mt-1 text-sm font-medium text-muted" data-testid="header-facts">{{ facts }}</p>
    </div>

    <div class="flex shrink-0 items-center gap-2">
      <slot name="stepper" />
    </div>
  </header>
</template>
