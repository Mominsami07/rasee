import { describe, expect, it } from 'vitest'
import {
  NO_VALUE,
  factSentence,
  formatFreeDuration,
  freeMinutesOf,
  greetingFor,
  proposalStatusLabel,
  segmentStyle,
  stripSegments,
  stripWindow,
  suggestionBanner,
  taskPill,
  taskTone,
  timelineAxis,
  timelineLayout,
} from '../dashboardFacts'
import type { DailyPlanBlockResponse, DashboardTaskSections } from '../../services/dashboardApi'

const SECTIONS: DashboardTaskSections = {
  overdue: [{ id: 'o', title: 'Overdue', priority: 'high', dueDate: '2026-12-01', status: 'todo' }],
  dueToday: [],
  highPriority: [
    { id: 's', title: 'Soon', priority: 'high', dueDate: '2026-12-10', status: 'todo' },
  ],
  inProgress: [{ id: 'p', title: 'Working', priority: 'medium', dueDate: null, status: 'inProgress' }],
}

function block(overrides: Partial<DailyPlanBlockResponse> = {}): DailyPlanBlockResponse {
  return {
    taskId: 'x',
    taskTitle: 'Task',
    start: '2026-12-08T11:00:00+01:00',
    end: '2026-12-08T12:00:00+01:00',
    reason: 'Reason',
    proposalId: null,
    proposalStatus: null,
    ...overrides,
  }
}

describe('dashboardFacts', () => {
  it('greets with the time of day and the name, or without the comma', () => {
    expect(greetingFor(new Date(2026, 11, 8, 0, 0), 'Alex')).toBe('Good morning, Alex.')
    expect(greetingFor(new Date(2026, 11, 8, 12, 0), 'Alex')).toBe('Good afternoon, Alex.')
    expect(greetingFor(new Date(2026, 11, 8, 18, 0), 'Alex')).toBe('Good evening, Alex.')
    expect(greetingFor(new Date(2026, 11, 8, 9, 0), '  ')).toBe('Good morning.')
  })

  it.each([
    [0, '0m'],
    [45, '45m'],
    [150, '2h 30m'],
    [480, '8h'],
  ])('formats %i minutes as %s', (minutes, expected) => {
    expect(formatFreeDuration(minutes)).toBe(expected)
  })

  it('sums the free slots and keeps the no-value marker', () => {
    expect(
      freeMinutesOf([
        { start: '2026-12-08T09:00:00+01:00', end: '2026-12-08T10:00:00+01:00' },
        { start: '2026-12-08T14:00:00+01:00', end: '2026-12-08T14:30:00+01:00' },
      ]),
    ).toBe(90)
    expect(NO_VALUE).toBe('—')
  })

  it('builds the fact sentence from numbers only', () => {
    expect(factSentence(2, 480)).toBe('2 things are overdue, but you have 8h free today.')
    expect(factSentence(0, 60)).toBe('You have 1h free today.')
    expect(factSentence(1, 0)).toBe('One thing is overdue.')
    expect(factSentence(0, 0)).toBe('Nothing is overdue, and today is fully booked.')
    expect(factSentence(3, null)).toBe('3 things are overdue.')
  })

  it('tones a block by its task state', () => {
    expect(taskTone(SECTIONS, 'o', '2026-12-08')).toBe('danger')
    expect(taskTone(SECTIONS, 'p', '2026-12-08')).toBe('success')
    expect(taskTone(SECTIONS, 's', '2026-12-08')).toBe('warning')
    expect(taskTone(SECTIONS, 'x', '2026-12-08')).toBe('primary')
    // A due date more than two days away is not "due soon".
    expect(taskTone(SECTIONS, 's', '2026-12-01')).toBe('primary')
    expect(taskPill(SECTIONS, 'o', '2026-12-08')?.label).toBe('Overdue')
    expect(taskPill(SECTIONS, 'x', '2026-12-08')).toBeNull()
  })

  it('clamps the axis to the blocks: first hour to one hour after the last end', () => {
    expect(timelineAxis([])).toEqual({ start: 0, end: 0 })
    expect(timelineAxis([block()])).toEqual({ start: 660, end: 780 })
    expect(
      timelineAxis([
        block({ start: '2026-12-08T09:00:00+01:00', end: '2026-12-08T11:00:00+01:00' }),
        block({ start: '2026-12-08T13:00:00+01:00', end: '2026-12-08T14:00:00+01:00' }),
      ]),
    ).toEqual({ start: 540, end: 900 })
    expect(
      timelineAxis([block({ start: '2026-12-08T06:30:00+01:00', end: '2026-12-08T20:15:00+01:00' })]),
    ).toEqual({ start: 360, end: 1260 })
  })

  // Mandatory 1: the blocks are flow items: gap = idle time before, min-height = duration.
  it('lays the blocks out in flow: the gap before a block and its duration as min-height', () => {
    const blocks = [
      block({ start: '2026-12-08T13:00:00+01:00', end: '2026-12-08T13:30:00+01:00' }),
      block({ start: '2026-12-08T13:30:00+01:00', end: '2026-12-08T14:30:00+01:00' }),
      block({ start: '2026-12-08T15:00:00+01:00', end: '2026-12-08T15:30:00+01:00' }),
    ]
    const layout = timelineLayout(blocks)

    // In start order, each block named by its index in the plan.
    expect(layout.map((box) => box.index)).toEqual([0, 1, 2])
    // Back to back: no gap; then the 30-minute idle time between 14:30 and 15:00.
    expect(layout.map((box) => box.gapPx)).toEqual([0, 0, 30])
    // The duration in px (60 per hour), with the 44px floor for a short block.
    expect(layout.map((box) => box.minHeightPx)).toEqual([44, 60, 44])
    // Compact below 45 minutes is kept, a longer block is not compact.
    expect(layout.map((box) => box.compact)).toEqual([true, false, true])
  })

  it('stacks an overlapping plan back to back: a negative gap becomes 0', () => {
    const layout = timelineLayout([
      block({ start: '2026-12-08T13:00:00+01:00', end: '2026-12-08T14:00:00+01:00' }),
      block({ start: '2026-12-08T13:30:00+01:00', end: '2026-12-08T14:30:00+01:00' }),
      block({ start: '2026-12-08T14:15:00+01:00', end: '2026-12-08T14:45:00+01:00' }),
    ])

    expect(layout.map((box) => box.gapPx)).toEqual([0, 0, 0])
    // A block of 45 minutes exactly is compact.
    expect(layout[2].compact).toBe(true)
    expect(layout[1].minHeightPx).toBe(60)
  })

  it('builds the strip segments and their positions', () => {
    const busy = [{ start: '2026-12-08T23:00:00+01:00', end: '2026-12-09T01:00:00+01:00' }]
    const free = [{ start: '2026-12-08T09:00:00+01:00', end: '2026-12-08T17:00:00+01:00' }]

    const segments = stripSegments(busy, free)
    expect(segments.map((segment) => segment.kind)).toEqual(['free', 'busy'])
    expect(segments[1]).toMatchObject({ start: 23 * 60, end: 25 * 60 })

    const window = stripWindow(busy, free)
    expect(window).toEqual({ start: 9 * 60, end: 25 * 60 })
    expect(segmentStyle(segments[0], window)).toEqual({ left: '0%', width: '50%' })
  })

  it('labels every proposal status honestly', () => {
    expect(proposalStatusLabel('proposed')).toBe('Proposed')
    expect(proposalStatusLabel('approving')).toBe('Approving')
    expect(proposalStatusLabel('created')).toBe('Added to calendar')
    expect(proposalStatusLabel('rejected')).toBe('Rejected')
    expect(proposalStatusLabel('failed')).toBe('Failed')
    expect(proposalStatusLabel(null)).toBe('')
  })

  it('words the one-line banner of a decided suggestion', () => {
    const suggestion = {
      id: 's',
      kind: 'setPriority' as const,
      taskId: 't',
      taskTitle: 'Write the report',
      value: 'High',
      reason: 'It is overdue.',
      status: 'proposed' as const,
    }
    expect(suggestionBanner(suggestion, 'Set priority → High')).toBeNull()
    expect(suggestionBanner({ ...suggestion, status: 'applied' }, 'Set priority → High')).toEqual({
      text: '✓ Applied: Set priority → High · Write the report',
      tone: 'success',
      kind: 'applied',
    })
    expect(suggestionBanner({ ...suggestion, status: 'failed' }, 'Set priority → High')).toEqual({
      text: 'Not applied: failed',
      tone: 'danger',
      kind: 'not-applied',
    })
    expect(suggestionBanner({ ...suggestion, status: 'rejected' }, 'Set priority → High')?.text).toBe(
      'Rejected',
    )
    expect(
      suggestionBanner({ ...suggestion, status: 'superseded' }, 'Set priority → High')?.text,
    ).toBe('Superseded by a newer plan')
    // The server's answer of a decision made in this session wins over the stored status.
    expect(
      suggestionBanner(suggestion, 'Set priority → High', {
        id: 's',
        status: 'failed',
        errorCode: 'task_not_found',
        message: 'The change was not applied to the task.',
      }),
    ).toEqual({ text: 'Not applied: task_not_found', tone: 'danger', kind: 'not-applied' })
  })
})
