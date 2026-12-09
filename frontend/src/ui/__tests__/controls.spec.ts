import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import SegmentedControl from '../SegmentedControl.vue'
import ToggleSwitch from '../ToggleSwitch.vue'
import SelectPill from '../SelectPill.vue'
import SearchInput from '../SearchInput.vue'
import DateStepper from '../DateStepper.vue'

describe('SegmentedControl', () => {
  const options = [
    { value: 'day', label: 'Day' },
    { value: 'week', label: 'Week' },
  ]

  it('is a labelled group with the active option pressed', () => {
    const wrapper = mount(SegmentedControl, {
      props: { options, modelValue: 'week', label: 'View' },
    })

    expect(wrapper.get('[role="group"]').attributes('aria-label')).toBe('View')
    const buttons = wrapper.findAll('button')
    expect(buttons[0].attributes('aria-pressed')).toBe('false')
    expect(buttons[1].attributes('aria-pressed')).toBe('true')
    expect(buttons[1].classes()).toContain('bg-inverse')
  })

  it('emits the chosen value and ignores the active one', async () => {
    const wrapper = mount(SegmentedControl, {
      props: { options, modelValue: 'day', label: 'View' },
    })

    await wrapper.findAll('button')[1].trigger('click')
    expect(wrapper.emitted('update:modelValue')).toEqual([['week']])

    await wrapper.findAll('button')[0].trigger('click')
    expect(wrapper.emitted('update:modelValue')).toHaveLength(1)
  })

  it('uses the soft fill with tone="soft"', () => {
    const wrapper = mount(SegmentedControl, {
      props: { options, modelValue: 'day', label: 'View', tone: 'soft' },
    })

    expect(wrapper.findAll('button')[0].classes()).toContain('bg-primary-soft')
  })
})

describe('ToggleSwitch', () => {
  it('is a switch with aria-checked', () => {
    const wrapper = mount(ToggleSwitch, { props: { modelValue: false, label: 'Overdue only' } })
    const button = wrapper.get('[role="switch"]')

    expect(button.attributes('aria-checked')).toBe('false')
    expect(button.attributes('aria-label')).toBe('Overdue only')
    expect(button.classes()).toContain('bg-line')
  })

  it('is tinted primary when on', () => {
    const wrapper = mount(ToggleSwitch, { props: { modelValue: true, label: 'On' } })

    expect(wrapper.get('[role="switch"]').attributes('aria-checked')).toBe('true')
    expect(wrapper.get('[role="switch"]').classes()).toContain('bg-primary')
  })

  it('toggles with a click', async () => {
    const wrapper = mount(ToggleSwitch, { props: { modelValue: false, label: 'On' } })
    await wrapper.get('[role="switch"]').trigger('click')

    expect(wrapper.emitted('update:modelValue')).toEqual([[true]])
  })

  it('toggles with Enter and ignores other keys', async () => {
    const wrapper = mount(ToggleSwitch, { props: { modelValue: false, label: 'On' } })
    const button = wrapper.get('[role="switch"]')

    await button.trigger('keydown', { key: 'a' })
    expect(wrapper.emitted('update:modelValue')).toBeUndefined()

    await button.trigger('keydown', { key: 'Enter' })
    expect(wrapper.emitted('update:modelValue')).toEqual([[true]])
  })

  it('does not toggle when disabled', async () => {
    const wrapper = mount(ToggleSwitch, {
      props: { modelValue: false, label: 'On', disabled: true },
    })

    await wrapper.get('[role="switch"]').trigger('click')
    expect(wrapper.emitted('update:modelValue')).toBeUndefined()
    expect(wrapper.get('[role="switch"]').attributes('disabled')).toBeDefined()
  })
})

describe('SelectPill', () => {
  const options = [
    { value: 'due', label: 'Due date' },
    { value: 'title', label: 'Title' },
  ]

  it('is a native select with a label and the current value', () => {
    const wrapper = mount(SelectPill, {
      props: { options, modelValue: 'title', label: 'Sort' },
    })
    const select = wrapper.get('select')

    expect(select.attributes('aria-label')).toBe('Sort')
    expect((select.element as HTMLSelectElement).value).toBe('title')
    expect(wrapper.findAll('option')).toHaveLength(2)
  })

  it('emits the chosen value on change', async () => {
    const wrapper = mount(SelectPill, {
      props: { options, modelValue: 'due', label: 'Sort' },
    })

    await wrapper.get('select').setValue('title')
    expect(wrapper.emitted('update:modelValue')).toEqual([['title']])
  })

  it('shows a placeholder option and can be disabled', () => {
    const wrapper = mount(SelectPill, {
      props: { options, modelValue: '', label: 'Category', placeholder: 'All categories', disabled: true },
    })

    expect(wrapper.findAll('option')[0].text()).toBe('All categories')
    expect(wrapper.get('select').attributes('disabled')).toBeDefined()
  })
})

describe('SearchInput', () => {
  it('is a labelled search field with a placeholder', () => {
    const wrapper = mount(SearchInput, { props: { modelValue: '', label: 'Search tasks' } })
    const input = wrapper.get('input')

    expect(input.attributes('type')).toBe('search')
    expect(input.attributes('aria-label')).toBe('Search tasks')
    expect(input.attributes('placeholder')).toBe('Search…')
  })

  it('emits every typed value', async () => {
    const wrapper = mount(SearchInput, { props: { modelValue: '' } })

    await wrapper.get('input').setValue('report')
    expect(wrapper.emitted('update:modelValue')).toEqual([['report']])
  })

  it('emits search on Enter and clears on Escape', async () => {
    const wrapper = mount(SearchInput, { props: { modelValue: 'report' } })
    const input = wrapper.get('input')

    await input.trigger('keydown', { key: 'Enter' })
    expect(wrapper.emitted('search')).toEqual([['report']])

    await input.trigger('keydown', { key: 'Escape' })
    expect(wrapper.emitted('update:modelValue')?.at(-1)).toEqual([''])
    expect(wrapper.emitted('clear')).toHaveLength(1)
  })

  it('shows the clear button only with text and clears on click', async () => {
    const empty = mount(SearchInput, { props: { modelValue: '' } })
    expect(empty.find('button[aria-label="Clear search"]').exists()).toBe(false)

    const filled = mount(SearchInput, { props: { modelValue: 'x' } })
    const clear = filled.get('button[aria-label="Clear search"]')
    await clear.trigger('click')
    expect(filled.emitted('update:modelValue')).toEqual([['']])
    expect(filled.emitted('clear')).toHaveLength(1)
  })

  it('can be disabled', () => {
    const wrapper = mount(SearchInput, { props: { modelValue: '', disabled: true } })

    expect(wrapper.get('input').attributes('disabled')).toBeDefined()
  })
})

describe('DateStepper', () => {
  it('shows the date between the previous and next buttons', () => {
    const wrapper = mount(DateStepper, { props: { date: 'Wed, 9 Dec 2026' } })

    expect(wrapper.text()).toContain('Wed, 9 Dec 2026')
    expect(wrapper.find('[aria-label="Previous day"]').exists()).toBe(true)
    expect(wrapper.find('[aria-label="Next day"]').exists()).toBe(true)
  })

  it('emits previous, next and today', async () => {
    const wrapper = mount(DateStepper, { props: { date: 'Wed, 9 Dec 2026' } })

    await wrapper.get('[aria-label="Previous day"]').trigger('click')
    await wrapper.get('[aria-label="Next day"]').trigger('click')
    await wrapper.get('[data-testid="date-stepper-today"]').trigger('click')

    expect(wrapper.emitted('previous')).toHaveLength(1)
    expect(wrapper.emitted('next')).toHaveLength(1)
    expect(wrapper.emitted('today')).toHaveLength(1)
  })

  it('disables every button when disabled', () => {
    const wrapper = mount(DateStepper, { props: { date: 'Today', disabled: true } })

    expect(wrapper.findAll('button').every((button) => button.attributes('disabled') !== undefined)).toBe(true)
  })
})
