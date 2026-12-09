<script setup lang="ts">
/**
 * The timeline of the day's plan (design-tracking.md 3 R-02, image 3 style, image 1 colours).
 *
 * - The blocks are a vertical list in normal document flow, ordered by start: each block's
 *   margin-top is the idle time before it (60px per hour) and its min-height is its duration
 *   (60px per hour), and it grows with its content, so a block can never overlap another.
 * - The hour label of a plan sits in the block's own left gutter (its start time), not on a
 *   separate axis that could no longer line up with flow items. The title line therefore shows
 *   only the end time ("→ 11:00") as a duration hint: the start is never printed twice.
 * - A block of 45 minutes or less is compact: the end time, the title and the status pill on
 *   one line, the reason on one truncated line (the full text in the title), and a small icon
 *   button ("Add <title> to calendar").
 * - The left accent border follows the task state: overdue danger, in progress success, due
 *   within 2 days warning, anything else primary-soft. A status pill says the same.
 * - The task title links to the task's edit page (B-009) when the task is known.
 * - "Add to calendar" (D-016) is offered only for a future block without a proposal. The
 *   endpoint stores a *proposal*: nothing reaches Google Calendar from here, and the wording
 *   says so. A block with a proposal shows its server status and a link to review it.
 *
 * Every title and reason is untrusted text: interpolated only, never markup.
 */
import { computed, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { CalendarPlus, CircleCheck, CircleX, Hourglass, TriangleAlert } from 'lucide-vue-next'
import BaseButton from '../../ui/BaseButton.vue'
import IconButton from '../../ui/IconButton.vue'
import Pill from '../../ui/Pill.vue'
import { formatTime, formatTimeRange } from '../../calendar/calendarView'
import {
  TIMELINE_ACCENT,
  allTasks,
  clockText,
  isFutureBlock,
  proposalStatusLabel,
  proposalStatusTone,
  taskPill,
  taskTone,
  timelineLayout,
  wallMinutes,
  type TimelineTone,
} from '../../dashboard/dashboardFacts'
import {
  createBlockProposal,
  isBlockAlreadyProposed,
  isPlanSuperseded,
  type DailyPlanBlockResponse,
  type DashboardTaskSections,
} from '../../services/dashboardApi'
import type { CalendarProposalStatus } from '../../services/calendarApi'
import type { ApiError } from '../../services/http'
import { useSyncStore } from '../../stores/sync'

const props = defineProps<{
  planId: string
  blocks: DailyPlanBlockResponse[]
  sections: DashboardTaskSections
  planDate: string
  timeZone: string
  /** The instant "future" is measured from (a fixed one in tests). */
  now?: Date
}>()

const sync = useSyncStore()

/** The proposal state shown per block index, seeded from the plan response. */
const proposals = ref<Record<number, { id: string | null; status: CalendarProposalStatus | null }>>(
  Object.fromEntries(
    props.blocks.map((block, index) => [
      index,
      { id: block.proposalId, status: block.proposalStatus },
    ]),
  ),
)

const busyIndex = ref<number | null>(null)
const errors = ref<Record<number, string>>({})

// A reloaded plan (a new generation, or the same plan after a refresh) is the new truth.
watch(
  () => props.blocks,
  (blocks) => {
    proposals.value = Object.fromEntries(
      blocks.map((block, index) => [
        index,
        { id: block.proposalId, status: block.proposalStatus },
      ]),
    )
    errors.value = {}
  },
)

const now = computed(() => props.now ?? new Date())

/** The blocks in flow: start order, the gap above each and its minimum height. */
const boxes = computed(() => timelineLayout(props.blocks))

/** The start time in a block's left gutter (`HH:mm`). */
function gutterText(block: DailyPlanBlockResponse): string {
  return clockText(wallMinutes(block.start))
}

/** Every task of the briefing, for the title links (B-009). */
const knownTasks = computed(() => new Set(allTasks(props.sections).map((task) => task.id)))

function taskLink(block: DailyPlanBlockResponse): string | null {
  return knownTasks.value.has(block.taskId) ? `/tasks/${block.taskId}/edit` : null
}

function tone(block: DailyPlanBlockResponse): TimelineTone {
  return taskTone(props.sections, block.taskId, props.planDate)
}

function pill(block: DailyPlanBlockResponse) {
  return taskPill(props.sections, block.taskId, props.planDate)
}

/** The end time as a duration hint (`→ 11:00`): the start is already in the gutter. */
function endText(block: DailyPlanBlockResponse): string {
  return `→ ${formatTime(block.end, props.timeZone)}`
}

/** The full range, for the hover title of the end hint. */
function rangeText(block: DailyPlanBlockResponse): string {
  return formatTimeRange(block.start, block.end, props.timeZone)
}

function canPropose(index: number, block: DailyPlanBlockResponse): boolean {
  return isFutureBlock(block, now.value) && !proposals.value[index]?.id
}

function proposalId(index: number): string | null {
  return proposals.value[index]?.id ?? null
}

function proposalStatus(index: number): CalendarProposalStatus | null {
  return proposals.value[index]?.status ?? null
}

/** The accessible name of the compact icon button. */
function proposeLabel(block: DailyPlanBlockResponse): string {
  return `Add ${block.taskTitle} to calendar`
}

/** The status icon: a created event is the only one that claims the calendar has it. */
function statusIcon(status: CalendarProposalStatus | null) {
  switch (status) {
    case 'created':
      return CircleCheck
    case 'failed':
      return CircleX
    case 'approving':
      return Hourglass
    default:
      return TriangleAlert
  }
}

/** The field error text of a 400 (e.g. the block already started). */
function fieldErrorText(error: ApiError): string {
  const messages: string[] = []
  for (const [field, list] of Object.entries(error.errors)) {
    for (const message of list) {
      messages.push(field === 'body' ? message : `${field}: ${message}`)
    }
  }
  return messages.length > 0 ? messages.join(' ') : error.message
}

async function addToCalendar(index: number): Promise<void> {
  if (busyIndex.value !== null) {
    return
  }
  busyIndex.value = index
  const { [index]: _old, ...rest } = errors.value
  errors.value = rest

  try {
    const proposal = await createBlockProposal(props.planId, index)
    proposals.value = { ...proposals.value, [index]: { id: proposal.id, status: proposal.status } }
    sync.markStale('proposals')
  } catch (caught) {
    if (isBlockAlreadyProposed(caught)) {
      proposals.value = {
        ...proposals.value,
        [index]: { id: caught.proposalId, status: 'proposed' },
      }
    } else if (isPlanSuperseded(caught)) {
      errors.value = {
        ...errors.value,
        [index]: 'A newer plan replaced this one.',
      }
    } else if (caught instanceof Error && 'status' in caught) {
      errors.value = { ...errors.value, [index]: fieldErrorText(caught as ApiError) }
    } else {
      errors.value = { ...errors.value, [index]: 'The proposal could not be created.' }
    }
  } finally {
    busyIndex.value = null
  }
}
</script>

<template>
  <div data-testid="plan-timeline">
    <div
      v-if="blocks.length > 0"
      class="flex flex-col rounded-lg border border-line bg-surface p-2"
      role="list"
      aria-label="Time blocks of the plan"
      data-testid="timeline-list"
    >
      <article
        v-for="box in boxes"
        :key="`${blocks[box.index].taskId}-${box.index}`"
        role="listitem"
        class="relative rounded-md border border-l-4 border-line bg-surface-2 py-1.5 pl-14 pr-3 text-ink"
        :class="TIMELINE_ACCENT[tone(blocks[box.index])]"
        :style="{ marginTop: `${box.gapPx}px`, minHeight: `${box.minHeightPx}px` }"
        :data-testid="`plan-block-${box.index}`"
        :data-tone="tone(blocks[box.index])"
        :data-compact="box.compact ? 'true' : 'false'"
        :data-gap="box.gapPx"
      >
        <!-- The start time in the block's own left gutter (no separate axis to line up). -->
        <span
          class="absolute left-2 top-1.5 font-mono text-[11px] font-medium text-muted"
          :data-testid="`block-gutter-${box.index}`"
          aria-hidden="true"
        >
          {{ gutterText(blocks[box.index]) }}
        </span>
        <!-- Compact (45 minutes or less): time, title, pill on one line; reason truncated. -->
        <template v-if="box.compact">
          <div class="flex min-w-0 items-center gap-2">
            <span
              class="shrink-0 font-mono text-xs text-muted"
              :title="rangeText(blocks[box.index])"
              :data-testid="`block-time-${box.index}`"
            >
              {{ endText(blocks[box.index]) }}
            </span>
            <RouterLink
              v-if="taskLink(blocks[box.index])"
              :to="taskLink(blocks[box.index])!"
              class="min-w-0 truncate text-sm font-semibold text-ink underline-offset-2 hover:underline focus-visible:underline focus-visible:outline-none"
              :data-testid="`block-title-${box.index}`"
            >
              {{ blocks[box.index].taskTitle }}
            </RouterLink>
            <span
              v-else
              class="min-w-0 truncate text-sm font-semibold"
              :data-testid="`block-title-${box.index}`"
            >
              {{ blocks[box.index].taskTitle }}
            </span>
            <Pill
              v-if="pill(blocks[box.index])"
              :tone="pill(blocks[box.index])!.tone"
              :data-testid="`block-status-${box.index}`"
            >
              {{ pill(blocks[box.index])!.label }}
            </Pill>
            <IconButton
              v-if="canPropose(box.index, blocks[box.index])"
              class="ml-auto"
              size="sm"
              tone="primary"
              :label="proposeLabel(blocks[box.index])"
              :disabled="busyIndex !== null"
              :data-testid="`block-propose-${box.index}`"
              @click="addToCalendar(box.index)"
            >
              <CalendarPlus :size="14" aria-hidden="true" />
            </IconButton>
            <Pill
              v-if="proposalStatus(box.index)"
              class="ml-auto"
              :tone="proposalStatusTone(proposalStatus(box.index))"
              :data-testid="`block-proposal-status-${box.index}`"
            >
              <component :is="statusIcon(proposalStatus(box.index))" :size="12" aria-hidden="true" />
              {{ proposalStatusLabel(proposalStatus(box.index)) }}
            </Pill>
          </div>
          <p
            class="mt-0.5 min-w-0 truncate text-xs text-muted"
            :title="blocks[box.index].reason"
            :data-testid="`block-reason-${box.index}`"
          >
            {{ blocks[box.index].reason }}
          </p>
        </template>

        <!-- Regular: everything on its own line. -->
        <template v-else>
          <div class="flex flex-wrap items-center gap-2">
            <span
              class="font-mono text-xs text-muted"
              :title="rangeText(blocks[box.index])"
              :data-testid="`block-time-${box.index}`"
            >
              {{ endText(blocks[box.index]) }}
            </span>
            <RouterLink
              v-if="taskLink(blocks[box.index])"
              :to="taskLink(blocks[box.index])!"
              class="min-w-0 truncate text-[15px] font-semibold text-ink underline-offset-2 hover:underline focus-visible:underline focus-visible:outline-none"
              :data-testid="`block-title-${box.index}`"
            >
              {{ blocks[box.index].taskTitle }}
            </RouterLink>
            <span
              v-else
              class="min-w-0 truncate text-[15px] font-semibold"
              :data-testid="`block-title-${box.index}`"
            >
              {{ blocks[box.index].taskTitle }}
            </span>
            <Pill
              v-if="pill(blocks[box.index])"
              :tone="pill(blocks[box.index])!.tone"
              :data-testid="`block-status-${box.index}`"
            >
              {{ pill(blocks[box.index])!.label }}
            </Pill>
          </div>

          <p class="mt-0.5 min-w-0 text-xs text-muted" :data-testid="`block-reason-${box.index}`">
            {{ blocks[box.index].reason }}
          </p>

          <div class="mt-1 flex flex-wrap items-center gap-2">
            <BaseButton
              v-if="canPropose(box.index, blocks[box.index])"
              variant="secondary"
              size="sm"
              :disabled="busyIndex !== null"
              :data-testid="`block-propose-${box.index}`"
              @click="addToCalendar(box.index)"
            >
              <CalendarPlus :size="14" aria-hidden="true" />
              {{ busyIndex === box.index ? 'Adding…' : 'Add to calendar' }}
            </BaseButton>

            <Pill
              v-if="proposalStatus(box.index)"
              :tone="proposalStatusTone(proposalStatus(box.index))"
              :data-testid="`block-proposal-status-${box.index}`"
            >
              <component :is="statusIcon(proposalStatus(box.index))" :size="12" aria-hidden="true" />
              {{ proposalStatusLabel(proposalStatus(box.index)) }}
            </Pill>

            <RouterLink
              v-if="proposalId(box.index)"
              :to="`/calendar/proposals/${proposalId(box.index)}`"
              class="text-xs font-semibold text-primary underline-offset-2 hover:underline"
              :data-testid="`block-proposal-link-${box.index}`"
            >
              Review in Calendar proposals
            </RouterLink>
          </div>
        </template>

        <p
          v-if="errors[box.index]"
          class="mt-1 text-xs font-medium text-danger"
          role="alert"
          :data-testid="`block-proposal-error-${box.index}`"
        >
          {{ errors[box.index] }}
        </p>
      </article>
    </div>
  </div>
</template>
