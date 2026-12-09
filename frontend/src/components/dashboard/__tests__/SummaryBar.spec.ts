import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import SummaryBar from '../SummaryBar.vue'
import type { DashboardSummaryResponse } from '../../../services/dashboardApi'

function makeSummary(overrides: Partial<DashboardSummaryResponse> = {}): DashboardSummaryResponse {
  return {
    date: '2026-12-08',
    timeZone: 'Europe/Berlin',
    generatedAt: '2026-12-08T18:00:00+01:00',
    completed: [
      { id: 'c1', title: 'Send invoice', priority: 'medium', dueDate: null, status: 'done' },
      { id: 'c2', title: 'Call Dana', priority: 'low', dueDate: null, status: 'done' },
    ],
    created: [{ id: 'n1', title: 'Book the train', priority: 'high', dueDate: null, status: 'todo' }],
    stillOverdue: [
      { id: 'o1', title: 'Write the report', priority: 'high', dueDate: '2026-12-01', status: 'todo' },
    ],
    calendar: { state: 'ok', eventCount: 3, busyMinutes: 150 },
    ...overrides,
  }
}

describe('SummaryBar', () => {
  // Mandatory 8: the numbers.
  it('shows Completed, Created and Overdue from the summary', () => {
    const wrapper = mount(SummaryBar, { props: { summary: makeSummary(), loading: false } })

    expect(wrapper.find('[data-testid="summary-completed"]').text()).toBe('2')
    expect(wrapper.find('[data-testid="summary-created"]').text()).toBe('1')
    expect(wrapper.find('[data-testid="summary-overdue"]').text()).toBe('1')
    expect(wrapper.find('[data-testid="summary-completed-titles"]').text()).toBe('Done: Send invoice, Call Dana')
  })

  it('shows the events and busy time of the calendar', () => {
    const wrapper = mount(SummaryBar, { props: { summary: makeSummary(), loading: false } })

    expect(wrapper.find('[data-testid="summary-calendar"]').text()).toBe('3 events · 2 h 30 min busy')
  })

  it('shows the calendar state note instead of zeros when the calendar is not ok', () => {
    const wrapper = mount(SummaryBar, {
      props: {
        summary: makeSummary({ calendar: { state: 'notConnected', eventCount: 0, busyMinutes: 0 } }),
        loading: false,
      },
    })

    expect(wrapper.find('[data-testid="summary-calendar"]').text()).toBe('Google is not connected.')
  })

  it('renders "—" before the summary arrives', () => {
    const wrapper = mount(SummaryBar, { props: { summary: null, loading: true } })

    expect(wrapper.find('[data-testid="summary-completed"]').text()).toBe('—')
    expect(wrapper.find('[data-testid="summary-calendar"]').text()).toBe('—')
    expect(wrapper.find('[data-testid="summary-loading"]').exists()).toBe(true)
  })
})
