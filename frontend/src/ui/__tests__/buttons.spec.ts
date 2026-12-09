import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import BaseButton from '../BaseButton.vue'
import IconButton from '../IconButton.vue'
import { createAppRouter } from '../../router'

describe('BaseButton', () => {
  it('renders a button with the default primary md look', () => {
    const wrapper = mount(BaseButton, { slots: { default: 'Save' } })
    const button = wrapper.get('button')

    expect(button.text()).toBe('Save')
    expect(button.attributes('type')).toBe('button')
    expect(button.classes()).toContain('bg-primary')
    expect(button.classes()).toContain('rounded-pill')
  })

  it.each([
    ['primary', 'bg-primary'],
    ['secondary', 'bg-surface'],
    ['ghost', 'bg-transparent'],
    ['danger', 'bg-danger'],
    ['success', 'bg-success'],
  ] as const)('renders the %s variant with its token class', (variant, expected) => {
    const wrapper = mount(BaseButton, { props: { variant } })

    expect(wrapper.get('button').classes()).toContain(expected)
  })

  it('renders the sm size with its own height', () => {
    const wrapper = mount(BaseButton, { props: { size: 'sm' } })

    expect(wrapper.get('button').classes()).toContain('h-[30px]')
  })

  it('is disabled and emits nothing when disabled', async () => {
    const wrapper = mount(BaseButton, { props: { disabled: true } })
    const button = wrapper.get('button')

    expect(button.attributes('disabled')).toBeDefined()
    expect(button.classes()).toContain('disabled:opacity-50')
    await button.trigger('click')
    expect(wrapper.emitted('click')).toBeUndefined()
  })

  it('emits click when pressed', async () => {
    const wrapper = mount(BaseButton)
    await wrapper.get('button').trigger('click')

    expect(wrapper.emitted('click')).toHaveLength(1)
  })

  it('submits a form when type is submit', () => {
    const wrapper = mount(BaseButton, { props: { type: 'submit' } })

    expect(wrapper.get('button').attributes('type')).toBe('submit')
  })

  it('becomes a link of the same look when `to` is given', async () => {
    const router = createAppRouter(createMemoryHistory())
    await router.push('/')
    await router.isReady()
    const wrapper = mount(BaseButton, {
      props: { to: '/tasks' },
      slots: { default: 'Tasks' },
      global: { plugins: [router] },
    })

    const link = wrapper.get('a')
    expect(link.text()).toBe('Tasks')
    expect(link.attributes('href')).toBe('/tasks')
    expect(link.classes()).toContain('rounded-pill')
    expect(wrapper.find('button').exists()).toBe(false)
  })
})

describe('IconButton', () => {
  it('needs a label: it is the accessible name and the tooltip', () => {
    const wrapper = mount(IconButton, { props: { label: 'Delete task' } })
    const button = wrapper.get('button')

    expect(button.attributes('aria-label')).toBe('Delete task')
    expect(button.attributes('title')).toBe('Delete task')
  })

  it('renders the tone classes', () => {
    const danger = mount(IconButton, { props: { label: 'Delete', tone: 'danger' } })
    const primary = mount(IconButton, { props: { label: 'Add', tone: 'primary' } })

    expect(danger.get('button').classes()).toContain('text-danger')
    expect(primary.get('button').classes()).toContain('text-primary')
  })

  it('reports an active state with aria-pressed', () => {
    const wrapper = mount(IconButton, { props: { label: 'Collapse', active: true } })

    expect(wrapper.get('button').attributes('aria-pressed')).toBe('true')
  })

  it('is disabled and emits nothing', async () => {
    const wrapper = mount(IconButton, { props: { label: 'Delete', disabled: true } })

    expect(wrapper.get('button').attributes('disabled')).toBeDefined()
    await wrapper.get('button').trigger('click')
    expect(wrapper.emitted('click')).toBeUndefined()
  })

  it('emits click when pressed', async () => {
    const wrapper = mount(IconButton, { props: { label: 'Delete' } })
    await wrapper.get('button').trigger('click')

    expect(wrapper.emitted('click')).toHaveLength(1)
  })
})
