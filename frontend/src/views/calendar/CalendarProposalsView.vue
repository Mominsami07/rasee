<script setup lang="ts">
/**
 * The local event proposals at `/calendar/proposals`, filtered by status. These are events this
 * app stored; nothing exists in Google Calendar until one is approved.
 *
 * Every proposal text is the user's own input, but it is still shown as text only.
 */
import { onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useCalendarStore } from '../../stores/calendar'
import type { CalendarProposalStatus } from '../../services/calendarApi'
import { formatWallTimeRange, proposalStatusTone } from '../../calendar/calendarView'
import BaseButton from '../../ui/BaseButton.vue'
import EmptyState from '../../ui/EmptyState.vue'
import FilterPill from '../../ui/FilterPill.vue'
import Pill from '../../ui/Pill.vue'

const store = useCalendarStore()
const { proposals, proposalsLoading, proposalsError } = storeToRefs(store)

const status = ref<CalendarProposalStatus | null>(null)

const statuses: { value: CalendarProposalStatus | null; text: string }[] = [
  { value: null, text: 'All' },
  { value: 'proposed', text: 'Proposed' },
  { value: 'created', text: 'Created' },
  { value: 'failed', text: 'Failed' },
  { value: 'rejected', text: 'Rejected' },
  { value: 'approving', text: 'Approving' },
]

async function load(next: CalendarProposalStatus | null = status.value): Promise<void> {
  status.value = next
  await store.loadProposals(next)
}

onMounted(() => {
  void load(null)
})
</script>

<template>
  <section
    aria-labelledby="proposals-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="proposals-view"
  >
    <header class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1
          id="proposals-heading"
          class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
        >
          Event proposals
        </h1>
        <p class="mt-0.5 max-w-[60ch] text-sm font-medium text-muted">
          These proposals live in this app only. An event reaches Google Calendar only when you
          approve it, and no invitations are ever sent.
        </p>
      </div>
      <div class="flex shrink-0 items-center gap-2">
        <BaseButton variant="secondary" size="sm" to="/calendar" data-testid="back-to-calendar">
          Back to the calendar
        </BaseButton>
      </div>
    </header>

    <div
      class="mt-5 flex flex-wrap gap-1.5"
      role="group"
      aria-label="Proposal status"
      data-testid="proposal-filters"
    >
      <FilterPill
        v-for="option in statuses"
        :key="option.text"
        :active="status === option.value"
        :data-testid="`proposal-filter-${option.value ?? 'all'}`"
        @click="load(option.value)"
      >
        {{ option.text }}
      </FilterPill>
    </div>

    <div
      v-if="proposalsError"
      class="mt-4 rounded-xl border border-danger bg-danger-soft p-4 text-sm font-medium text-danger"
      role="alert"
      data-testid="proposals-error"
    >
      {{ proposalsError.message }}
    </div>

    <ul
      v-if="proposalsLoading"
      class="mt-4 space-y-2"
      aria-hidden="true"
      data-testid="proposals-loading"
    >
      <li
        v-for="index in 3"
        :key="index"
        class="animate-pulse rounded-xl border border-line bg-surface p-4 shadow-card"
        data-testid="proposal-skeleton-row"
      >
        <div class="flex items-center gap-3">
          <span class="h-6 w-20 shrink-0 rounded-pill bg-surface-2" />
          <div class="min-w-0 flex-1 space-y-2">
            <span class="block h-3.5 w-1/3 rounded-pill bg-surface-2" />
            <span class="block h-3 w-1/4 rounded-pill bg-surface-2" />
          </div>
        </div>
      </li>
    </ul>

    <ul v-else-if="proposals.length > 0" class="mt-4 space-y-2" data-testid="proposals-list">
      <li v-for="proposal in proposals" :key="proposal.id">
        <RouterLink
          :to="`/calendar/proposals/${proposal.id}`"
          class="block w-full rounded-xl border border-line bg-surface p-4 text-left text-ink shadow-card transition-colors duration-150 ease-out hover:bg-surface-2"
          :data-testid="`proposal-item-${proposal.id}`"
        >
          <span class="flex flex-wrap items-center gap-2">
            <Pill
              :tone="proposalStatusTone(proposal.status)"
              data-testid="proposal-item-status"
            >
              {{ proposal.status }}
            </Pill>
            <span
              class="min-w-0 break-words text-[15px] font-semibold leading-[22px]"
              data-testid="proposal-item-summary"
            >
              {{ proposal.summary }}
            </span>
          </span>
          <span class="mt-1 block font-mono text-xs font-medium text-muted" data-testid="proposal-item-time">
            {{ proposal.timeZone }}: {{ formatWallTimeRange(proposal.start, proposal.end) }}
          </span>
        </RouterLink>
      </li>
    </ul>

    <EmptyState
      v-else
      class="mt-4"
      title="No proposal with this status."
      description="Create an event proposal from the calendar or the dashboard plan."
      data-testid="proposals-empty"
    />
  </section>
</template>
