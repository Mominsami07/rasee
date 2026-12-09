import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import DashboardHeader from '../DashboardHeader.vue'

const HOSTILE = '<img src=x onerror=alert(1)> <script>alert(2)</script>'

function mountHeader(props: Record<string, unknown> = {}) {
  return mount(DashboardHeader, {
    props: {
      date: '2026-12-08',
      name: 'Alex',
      overdue: 2,
      freeToday: 480,
      now: new Date(2026, 11, 8, 8, 30),
      ...props,
    },
  })
}

describe('DashboardHeader', () => {
  // Mandatory 1: greeting with and without a name.
  it('greets the user by name, with the comma', () => {
    const wrapper = mountHeader()

    expect(wrapper.find('[data-testid="header-greeting"]').text()).toBe('Good morning, Alex.')
  })

  it('greets without a name and without the comma', () => {
    const wrapper = mountHeader({ name: '' })

    expect(wrapper.find('[data-testid="header-greeting"]').text()).toBe('Good morning.')
  })

  // Mandatory 1: the time-of-day word for 3 fixed times.
  it.each([
    [new Date(2026, 11, 8, 8, 30), 'Good morning, Alex.'],
    [new Date(2026, 11, 8, 14, 5), 'Good afternoon, Alex.'],
    [new Date(2026, 11, 8, 21, 45), 'Good evening, Alex.'],
  ])('says the time of day for %s', (now, expected) => {
    const wrapper = mountHeader({ now })

    expect(wrapper.find('[data-testid="header-greeting"]').text()).toBe(expected)
  })

  it('shows the date line in the long form', () => {
    const wrapper = mountHeader()

    expect(wrapper.find('[data-testid="header-date"]').text()).toBe('Tuesday, 8 December 2026')
  })

  // Mandatory 1: hostile text in the name is literal.
  it('renders a hostile name literally', () => {
    const wrapper = mountHeader({ name: HOSTILE })

    expect(wrapper.find('[data-testid="header-greeting"]').text()).toContain(HOSTILE)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })

  // The fact sentence uses briefing numbers only.
  it('builds the fact sentence from the overdue count and the free time', () => {
    expect(mountHeader().find('[data-testid="header-facts"]').text()).toBe(
      '2 things are overdue, but you have 8h free today.',
    )
    expect(mountHeader({ overdue: 1, freeToday: 45 }).find('[data-testid="header-facts"]').text()).toBe(
      'One thing is overdue, but you have 45m free today.',
    )
    expect(mountHeader({ overdue: 0, freeToday: null }).find('[data-testid="header-facts"]').text()).toBe(
      'Nothing is overdue.',
    )
  })

  it('renders the stepper slot', () => {
    const wrapper = mount(DashboardHeader, {
      props: { date: '2026-12-08', name: '', overdue: 0, freeToday: 0 },
      slots: { stepper: '<span data-testid="stepper-slot">stepper</span>' },
    })

    expect(wrapper.find('[data-testid="stepper-slot"]').exists()).toBe(true)
  })
})
