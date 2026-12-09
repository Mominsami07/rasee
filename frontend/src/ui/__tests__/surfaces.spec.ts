import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { h } from 'vue'
import Card from '../Card.vue'
import KpiCard from '../KpiCard.vue'
import Pill from '../Pill.vue'
import FilterPill from '../FilterPill.vue'

describe('Card', () => {
  it('renders the plain surface with the xl radius and a border', () => {
    const wrapper = mount(Card, { slots: { default: 'Content' } })
    const card = wrapper.get('div')

    expect(card.text()).toBe('Content')
    expect(card.classes()).toContain('rounded-xl')
    expect(card.classes()).toContain('bg-surface')
    expect(card.classes()).toContain('border-line')
  })

  it.each([
    ['plain', 'bg-surface'],
    ['tinted', 'bg-surface-2'],
    ['inverse', 'bg-inverse'],
    ['accent', 'bg-surface-accent'],
  ] as const)('renders the %s variant', (variant, expected) => {
    const wrapper = mount(Card, { props: { variant } })

    expect(wrapper.get('div').classes()).toContain(expected)
  })

  it('can drop its padding or use a custom element', () => {
    const wrapper = mount(Card, { props: { padding: 'none', as: 'section' } })

    expect(wrapper.get('section').classes()).not.toContain('p-6')
  })
})

describe('KpiCard', () => {
  it('shows the label, the value and the hint', () => {
    const wrapper = mount(KpiCard, { props: { label: 'Overdue', value: 3, hint: '2 today' } })

    expect(wrapper.text()).toContain('Overdue')
    expect(wrapper.text()).toContain('3')
    expect(wrapper.text()).toContain('2 today')
  })

  it('uses the tone background and hides an empty hint', () => {
    const wrapper = mount(KpiCard, { props: { label: 'Free today', value: '8h', tone: 'success' } })

    expect(wrapper.get('div').classes()).toContain('bg-success-soft')
    expect(wrapper.findAll('p')).toHaveLength(2)
  })
})

describe('Pill', () => {
  it.each([
    ['neutral', 'bg-surface-2'],
    ['primary', 'bg-primary-soft'],
    ['success', 'bg-success-soft'],
    ['warning', 'bg-warning-soft'],
    ['danger', 'bg-danger-soft'],
    ['info', 'bg-info-soft'],
    ['muted', 'bg-surface-2'],
    ['ai', 'bg-ai-soft'],
  ] as const)('renders the %s tone', (tone, expected) => {
    const wrapper = mount(Pill, { props: { tone }, slots: { default: 'Text' } })

    expect(wrapper.get('span').classes()).toContain(expected)
    expect(wrapper.get('span').attributes('data-tone')).toBe(tone)
  })

  it('renders hostile text literally', () => {
    const wrapper = mount({
      render: () => h(Pill, null, { default: () => '<img src=x onerror=alert(1)>' }),
    })

    expect(wrapper.text()).toBe('<img src=x onerror=alert(1)>')
    expect(wrapper.find('img').exists()).toBe(false)
  })
})

describe('FilterPill', () => {
  it('is off by default (aria-pressed false, surface-2)', () => {
    const wrapper = mount(FilterPill, { slots: { default: 'Done' } })
    const button = wrapper.get('button')

    expect(button.attributes('aria-pressed')).toBe('false')
    expect(button.classes()).toContain('bg-surface-2')
  })

  it('is tinted primary when active', () => {
    const wrapper = mount(FilterPill, { props: { active: true } })
    const button = wrapper.get('button')

    expect(button.attributes('aria-pressed')).toBe('true')
    expect(button.classes()).toContain('bg-primary-soft')
    expect(button.classes()).toContain('text-primary')
  })

  it('emits a click and can be disabled', async () => {
    const wrapper = mount(FilterPill)
    await wrapper.get('button').trigger('click')
    expect(wrapper.emitted('click')).toHaveLength(1)

    const disabled = mount(FilterPill, { props: { disabled: true } })
    expect(disabled.get('button').attributes('disabled')).toBeDefined()
    await disabled.get('button').trigger('click')
    expect(disabled.emitted('click')).toBeUndefined()
  })
})
