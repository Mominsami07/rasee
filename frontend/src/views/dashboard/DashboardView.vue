<script setup lang="ts">
/**
 * The Dashboard at `/dashboard` (S5-03 / R-02, D-014): the day's facts, the AI plan, its
 * approvals, the calendar strip and the summary.
 *
 * - "From your data" (KpiRow, CalendarStrip): facts only, no AI.
 * - "Plan for the day" (PlanCard): the AI output, labelled "AI suggestion", with its
 *   assumptions and the per-suggestion approvals (ApprovalPanel).
 * - The summary bar: what happened, as counts.
 *
 * The URL query `date=yyyy-MM-dd` is the single source of truth (default: today, resolved by
 * the API); the DateStepper and the date field write it and the view loads from it.
 *
 * Every task title, event summary and AI text is untrusted data: it is interpolated only,
 * never rendered as HTML.
 */
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useDashboardStore } from '../../stores/dashboard'
import { useProfileStore } from '../../stores/profile'
import { useAssistantStore, describeError } from '../../stores/assistant'
import { useSyncStore } from '../../stores/sync'
import { toApiError } from '../../stores/tasks'
import type { ApiError } from '../../services/http'
import { freeMinutesOf } from '../../dashboard/dashboardFacts'
import { addDays, formatShortDayLabel } from '../../calendar/calendarView'
import DashboardHeader from '../../components/dashboard/DashboardHeader.vue'
import NamePrompt from '../../components/dashboard/NamePrompt.vue'
import CommandBar from '../../components/dashboard/CommandBar.vue'
import KpiRow from '../../components/dashboard/KpiRow.vue'
import PlanCard from '../../components/dashboard/PlanCard.vue'
import ApprovalPanel from '../../components/dashboard/ApprovalPanel.vue'
import CalendarStrip from '../../components/dashboard/CalendarStrip.vue'
import SummaryBar from '../../components/dashboard/SummaryBar.vue'
import DateStepper from '../../ui/DateStepper.vue'

const route = useRoute()
const router = useRouter()
const store = useDashboardStore()
const profile = useProfileStore()
const assistant = useAssistantStore()
const sync = useSyncStore()

const {
  briefing,
  briefingLoading,
  summary,
  summaryLoading,
  latestPlan,
  latestPlanLoading,
  latestPlanError,
  generating,
  generateError,
  suggestionOutcomes,
} = storeToRefs(store)
const { userName } = storeToRefs(profile)

function queryValue(key: string): string | null {
  const raw = route.query[key]
  const value = Array.isArray(raw) ? raw.find((entry) => typeof entry === 'string') : raw
  return typeof value === 'string' && value !== '' ? value : null
}

const requestedDate = computed(() => queryValue('date'))

/** The shown date: the URL, else the date the API answered for, else the browser's today. */
const currentDate = computed(() => {
  if (requestedDate.value) {
    return requestedDate.value
  }
  if (briefing.value) {
    return briefing.value.date
  }
  const now = new Date()
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`
})

function setDate(date: string | null): void {
  const query: Record<string, string> = {}
  for (const [key, value] of Object.entries(route.query)) {
    const first = Array.isArray(value) ? value[0] : value
    if (typeof first === 'string') {
      query[key] = first
    }
  }
  if (date) {
    query.date = date
  } else {
    delete query.date
  }
  void router.push({ query })
}

function step(days: number): void {
  setDate(addDays(currentDate.value, days))
}

function goToday(): void {
  // No date: the API resolves "today" in the planning zone.
  setDate(null)
}

function onDateInput(event: Event): void {
  const value = (event.target as HTMLInputElement).value
  setDate(value === '' ? null : value)
}

// --- Facts ----------------------------------------------------------------
const overdue = computed(() => briefing.value?.tasks.counts.overdue ?? 0)

/** The total free time today, or null when the calendar is not readable (the KPI shows "—"). */
const freeToday = computed<number | null>(() => {
  const calendar = briefing.value?.calendar
  return calendar && calendar.state === 'ok' ? freeMinutesOf(calendar.freeSlots) : null
})

// --- The plan -------------------------------------------------------------
const suggestions = computed(() => latestPlan.value?.suggestions ?? [])

function onGenerate(): void {
  void store.generate(requestedDate.value)
}

function onApprove(id: string): void {
  void store.approve(id)
}

function onReject(id: string): void {
  void store.reject(id)
}

// --- The command bar ------------------------------------------------------
const commandSending = ref(false)
const commandError = ref<string | null>(null)

/**
 * Creates a conversation with the text, sends it through the assistant store and opens it in
 * /assistant. An empty text does nothing; a failure is shown inline under the bar.
 */
async function onCommand(text: string): Promise<void> {
  if (commandSending.value) {
    return
  }
  commandSending.value = true
  commandError.value = null
  try {
    const id = await assistant.startConversation()
    await assistant.send(text)
    if (assistant.pendingMessage?.error) {
      commandError.value = describeError(assistant.pendingMessage.error).join(' ')
      return
    }
    await router.push(`/assistant/${id}`)
  } catch (caught) {
    commandError.value = describeError(toApiError(caught)).join(' ')
  } finally {
    commandSending.value = false
  }
}

// --- Loading --------------------------------------------------------------
watch(
  requestedDate,
  (date) => {
    void store.loadFacts(date)
    void store.loadLatestPlan(date)
  },
  { immediate: true },
)

/** After a decision: the dashboard is refreshed and tasks and plan are marked stale. */
watch(
  suggestionOutcomes,
  async (outcomes) => {
    const decided = Object.values(outcomes).some(
      (outcome) => !outcome.busy && (outcome.response !== null || outcome.error !== null),
    )
    if (!decided) {
      return
    }
    sync.markStale('tasks', 'plan')
    // The outcome banners stay: refreshPlan reloads the stored plan without clearing them.
    await Promise.all([store.loadFacts(requestedDate.value), store.refreshPlan()])
  },
  { deep: true },
)
</script>

<template>
  <section aria-labelledby="dashboard-heading" class="min-w-0 space-y-5" data-testid="dashboard-view">
    <DashboardHeader
      :date="currentDate"
      :name="userName"
      :overdue="overdue"
      :free-today="freeToday"
    >
      <template #stepper>
        <div class="flex flex-wrap items-center gap-2">
          <DateStepper
            :date="formatShortDayLabel(currentDate)"
            @previous="step(-1)"
            @next="step(1)"
            @today="goToday"
          />
          <label class="sr-only" for="dashboard-date">Day</label>
          <input
            id="dashboard-date"
            type="date"
            :value="currentDate"
            class="h-9 rounded-md bg-surface-2 px-2 text-sm text-ink outline-none focus-visible:ring-2 focus-visible:ring-focus"
            data-testid="dashboard-date"
            @change="onDateInput"
          />
        </div>
      </template>
    </DashboardHeader>

    <NamePrompt />

    <CommandBar :sending="commandSending" :error="commandError" @submit="onCommand" />

    <KpiRow :briefing="briefing" />

    <div class="grid min-w-0 gap-5 xl:grid-cols-3">
      <div class="min-w-0 xl:col-span-2">
        <PlanCard
          :plan="latestPlan"
          :loading="latestPlanLoading"
          :load-error="latestPlanError as ApiError | null"
          :generating="generating"
          :generate-error="generateError"
          :deciding="store.deciding"
          @generate="onGenerate"
        />
      </div>

      <div class="min-w-0">
        <ApprovalPanel
          :suggestions="suggestions"
          :outcomes="suggestionOutcomes"
          :deciding="store.deciding"
          @approve="onApprove"
          @reject="onReject"
        />
      </div>
    </div>

    <CalendarStrip :briefing="briefing" />

    <SummaryBar :summary="summary" :loading="summaryLoading" />
  </section>
</template>
