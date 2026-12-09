import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import KpiRow from '../KpiRow.vue'
import { createAppRouter } from '../../../router'
import type { DashboardBriefingResponse, TimeInterval } from '../../../services/dashboardApi'

function slot(start: string, end: string): TimeInterval {
  return { start, end }
}

function makeBriefing(overrides: Partial<DashboardBriefingResponse> = {}): DashboardBriefingResponse {
  return {
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    generatedAt: '2026-12-08T09:00:00+01:00',
    tasks: {
      sections: {
        overdue: [],
        dueToday: [],
        highPriority: [],
        inProgress: [
          { id: 't1', title: 'Draft', priority: 'medium', dueDate: null, status: 'inProgress' },
        ],
      },
      counts: { overdue: 3, dueToday: 1, open: 7 },
    },
    calendar: {
      state: 'ok',
      events: [],
      busy: [],
      allDayEventCount: 0,
      freeSlots: [slot('2026-12-08T09:00:00+01:00', '2026-12-08T11:30:00+01:00')],
    },
    ...overrides,
  }
}

function kpiText(wrapper: ReturnType<typeof mount>, testId: string): string {
  return wrapper.find(`[data-testid="${testId}"]`).text()
}

async function mountRow(briefing: DashboardBriefingResponse | null) {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/dashboard')
  await router.isReady()
  return mount(KpiRow, { props: { briefing }, global: { plugins: [router] } })
}

describe('KpiRow', () => {
  // Mandatory 2: the values and the label.
  it('shows the four KPI values under the label "From your data"', async () => {
    const wrapper = await mountRow(makeBriefing())

    expect(wrapper.find('[data-testid="kpi-label"]').text()).toBe('From your data')
    expect(kpiText(wrapper, 'kpi-overdue')).toContain('Overdue')
    expect(kpiText(wrapper, 'kpi-overdue')).toContain('3')
    expect(kpiText(wrapper, 'kpi-in-progress')).toContain('In progress')
    expect(kpiText(wrapper, 'kpi-in-progress')).toContain('1')
    expect(kpiText(wrapper, 'kpi-open')).toContain('Open tasks')
    expect(kpiText(wrapper, 'kpi-open')).toContain('7')
  })

  // Mandatory 2: the Free today formatting.
  it.each([
    [[], '0m'],
    [[slot('2026-12-08T09:00:00+01:00', '2026-12-08T09:45:00+01:00')], '45m'],
    [
      [
        slot('2026-12-08T09:00:00+01:00', '2026-12-08T11:00:00+01:00'),
        slot('2026-12-08T14:00:00+01:00', '2026-12-08T14:30:00+01:00'),
      ],
      '2h 30m',
    ],
    [[slot('2026-12-08T09:00:00+01:00', '2026-12-08T17:00:00+01:00')], '8h'],
  ])('formats the free time %# as %s', async (freeSlots, expected) => {
    const briefing = makeBriefing({
      calendar: { state: 'ok', events: [], busy: [], allDayEventCount: 0, freeSlots },
    })
    const wrapper = await mountRow(briefing)

    expect(kpiText(wrapper, 'kpi-free')).toContain(expected)
  })

  // Mandatory 2: "—" when the calendar is not ok.
  it.each(['notConnected', 'permissionMissing', 'unavailable'] as const)(
    'shows "—" for Free today when the calendar state is %s',
    async (state) => {
      const briefing = makeBriefing({
        calendar: { state, events: [], busy: [], allDayEventCount: 0, freeSlots: [] },
      })
      const wrapper = await mountRow(briefing)

      expect(kpiText(wrapper, 'kpi-free')).toContain('—')
      expect(kpiText(wrapper, 'kpi-free')).not.toContain('0m')
    },
  )

  it('shows "—" for every value before the briefing arrives', async () => {
    const wrapper = await mountRow(null)

    for (const id of ['kpi-overdue', 'kpi-in-progress', 'kpi-open', 'kpi-free']) {
      expect(kpiText(wrapper, id)).toContain('—')
    }
  })

  // Mandatory (R-02b, B-009): the task titles of the fact lists link to their task.
  it('links the task titles of the fact lists to /tasks/{id}/edit', async () => {
    const briefing = makeBriefing({
      tasks: {
        sections: {
          overdue: [{ id: 't1', title: 'Draft', priority: 'high', dueDate: '2026-12-01', status: 'todo' }],
          dueToday: [],
          highPriority: [],
          inProgress: [
            { id: 't2', title: 'Write it', priority: 'medium', dueDate: null, status: 'inProgress' },
          ],
        },
        counts: { overdue: 1, dueToday: 0, open: 2 },
      },
    })
    const wrapper = await mountRow(briefing)

    const overdue = wrapper.find('[data-testid="kpi-fact-link-overdue-0"]')
    expect(overdue.element.tagName).toBe('A')
    expect(overdue.attributes('href')).toBe('/tasks/t1/edit')
    expect(overdue.text()).toBe('Draft')
    expect(wrapper.find('[data-testid="kpi-fact-link-in-progress-0"]').attributes('href')).toBe(
      '/tasks/t2/edit',
    )
  })

  it('shows a task title without a link when the task id is unknown', async () => {
    const briefing = makeBriefing({
      tasks: {
        sections: {
          overdue: [{ id: '', title: 'Nameless task', priority: 'high', dueDate: null, status: 'todo' }],
          dueToday: [],
          highPriority: [],
          inProgress: [],
        },
        counts: { overdue: 1, dueToday: 0, open: 1 },
      },
    })
    const wrapper = await mountRow(briefing)

    const title = wrapper.find('[data-testid="kpi-fact-link-overdue-0"]')
    expect(title.element.tagName).toBe('SPAN')
    expect(title.text()).toBe('Nameless task')
    expect(wrapper.find('a').exists()).toBe(false)
  })

  // Mandatory (R-08): the tile counts every in-progress task, not only the section's.
  it('shows counts.inProgress in the tile and lists inProgressTasks when the section is empty', async () => {
    const briefing = makeBriefing({
      tasks: {
        sections: { overdue: [], dueToday: [], highPriority: [], inProgress: [] },
        counts: { overdue: 2, dueToday: 0, open: 5, inProgress: 3 },
        inProgressTasks: [
          { id: 'p1', title: 'Overdue one', priority: 'medium', dueDate: '2026-12-01', status: 'inProgress' },
          { id: 'p2', title: 'Overdue two', priority: 'high', dueDate: '2026-12-02', status: 'inProgress' },
          { id: 'p3', title: 'High one', priority: 'high', dueDate: null, status: 'inProgress' },
        ],
      },
    })
    const wrapper = await mountRow(briefing)

    expect(kpiText(wrapper, 'kpi-in-progress')).toContain('3')
    const line = wrapper.find('[data-testid="kpi-fact-in-progress"]')
    expect(line.exists()).toBe(true)
    expect(line.text()).toContain('In progress:')
    expect(line.text()).toContain('Overdue one')
    expect(line.text()).toContain('Overdue two')
    expect(line.text()).toContain('High one')
    expect(wrapper.find('[data-testid="kpi-fact-link-in-progress-0"]').attributes('href')).toBe(
      '/tasks/p1/edit',
    )
    expect(wrapper.find('[data-testid="kpi-fact-link-in-progress-2"]').attributes('href')).toBe(
      '/tasks/p3/edit',
    )
  })

  // Mandatory (R-08): an older response without the new fields keeps the old behaviour.
  it('falls back to sections.inProgress when counts.inProgress and inProgressTasks are absent', async () => {
    const briefing = makeBriefing({
      tasks: {
        sections: {
          overdue: [],
          dueToday: [],
          highPriority: [],
          inProgress: [
            { id: 't1', title: 'Draft', priority: 'medium', dueDate: null, status: 'inProgress' },
            { id: 't2', title: 'Send it', priority: 'low', dueDate: null, status: 'inProgress' },
          ],
        },
        counts: { overdue: 0, dueToday: 0, open: 2 },
      },
    })
    const wrapper = await mountRow(briefing)

    expect(kpiText(wrapper, 'kpi-in-progress')).toContain('2')
    expect(wrapper.find('[data-testid="kpi-fact-in-progress"]').text()).toContain('Draft')
    expect(wrapper.find('[data-testid="kpi-fact-in-progress"]').text()).toContain('Send it')
  })
})
