<script setup lang="ts">
/**
 * One proposal at `/calendar/proposals/:id` (a deep link): the editor of the route's proposal.
 */
import { computed, watch } from 'vue'
import { useRoute } from 'vue-router'
import { useCalendarStore } from '../../stores/calendar'
import EventProposalEditor from '../../components/calendar/EventProposalEditor.vue'
import BaseButton from '../../ui/BaseButton.vue'

const route = useRoute()
const store = useCalendarStore()

const proposalId = computed(() => {
  const id = route.params.id
  return typeof id === 'string' && id !== '' ? id : null
})

watch(
  proposalId,
  (id) => {
    if (id) {
      void store.openProposal(id)
    }
  },
  { immediate: true },
)
</script>

<template>
  <section
    aria-labelledby="proposal-page-heading"
    class="mx-auto min-w-0 max-w-[960px]"
    data-testid="proposal-page"
  >
    <header class="flex flex-wrap items-start justify-between gap-3">
      <div class="min-w-0">
        <h1
          id="proposal-page-heading"
          class="font-display text-[32px] leading-[38px] font-extrabold tracking-[-0.02em] text-ink"
        >
          Event proposal
        </h1>
        <p class="mt-0.5 text-sm font-medium text-muted">
          Check the details, then approve it to create the event in Google Calendar.
        </p>
      </div>
      <div class="flex shrink-0 items-center gap-2">
        <BaseButton variant="secondary" size="sm" to="/calendar/proposals" data-testid="back-to-proposals">
          All proposals
        </BaseButton>
      </div>
    </header>

    <div class="mt-5">
      <EventProposalEditor />
    </div>
  </section>
</template>
