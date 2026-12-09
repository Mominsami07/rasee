import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { defineComponent, h, nextTick, ref } from 'vue'
import Modal from '../Modal.vue'
import Disclosure from '../Disclosure.vue'
import EmptyState from '../EmptyState.vue'
import Spinner from '../Spinner.vue'
import BaseButton from '../BaseButton.vue'

describe('Modal', () => {
  function mountModal(open = true) {
    return mount(Modal, {
      props: { open, title: 'Your name' },
      slots: { default: '<input aria-label="Name" /><button type="button">Save</button>' },
      attachTo: document.body,
    })
  }

  it('renders nothing when closed', () => {
    const wrapper = mountModal(false)

    expect(document.querySelector('[role="dialog"]')).toBeNull()
    wrapper.unmount()
  })

  it('is a modal dialog with its accessible name', async () => {
    const wrapper = mountModal()
    await nextTick()

    const dialog = document.querySelector('[role="dialog"]') as HTMLElement
    expect(dialog).not.toBeNull()
    expect(dialog.getAttribute('aria-modal')).toBe('true')
    expect(dialog.getAttribute('aria-label')).toBe('Your name')
    expect(dialog.textContent).toContain('Your name')
    wrapper.unmount()
  })

  it('moves the focus into the dialog and returns it on close', async () => {
    const opener = document.createElement('button')
    document.body.appendChild(opener)
    opener.focus()

    const wrapper = mountModal()
    await nextTick()
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Name')

    await wrapper.setProps({ open: false })
    await nextTick()
    expect(document.activeElement).toBe(opener)

    wrapper.unmount()
    opener.remove()
  })

  it('closes on Escape and on the backdrop, but not inside the dialog', async () => {
    const wrapper = mountModal()
    await nextTick()

    const backdrop = document.querySelector('[data-testid="modal-backdrop"]') as HTMLElement
    backdrop.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))
    expect(wrapper.emitted('close')).toHaveLength(1)

    ;(document.querySelector('[role="dialog"]') as HTMLElement).click()
    expect(wrapper.emitted('close')).toHaveLength(1)

    backdrop.click()
    expect(wrapper.emitted('close')).toHaveLength(2)

    wrapper.unmount()
  })

  it('keeps the tab key inside the dialog', async () => {
    const wrapper = mountModal()
    await nextTick()

    const dialog = document.querySelector('[role="dialog"]') as HTMLElement
    const elements = dialog.querySelectorAll<HTMLElement>('input, button')
    const last = elements[elements.length - 1]
    last.focus()

    last.dispatchEvent(new KeyboardEvent('keydown', { key: 'Tab', bubbles: true }))
    expect(document.activeElement).toBe(elements[0])

    elements[0].dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Tab', shiftKey: true, bubbles: true }),
    )
    expect(document.activeElement).toBe(last)

    wrapper.unmount()
  })
})

describe('Disclosure', () => {
  it('is collapsed by default and toggles with aria-expanded', async () => {
    const wrapper = mount(Disclosure, {
      props: { summary: 'Assumptions the AI made (2)' },
      slots: { default: '<p>First assumption</p>' },
    })

    const button = wrapper.get('button')
    expect(button.text()).toContain('Assumptions the AI made (2)')
    expect(button.attributes('aria-expanded')).toBe('false')
    expect(wrapper.get('[role="region"]').attributes('style')).toContain('display: none')

    await button.trigger('click')
    expect(button.attributes('aria-expanded')).toBe('true')
    expect(wrapper.get('[role="region"]').attributes('style') ?? '').not.toContain('display: none')
    expect(wrapper.get('[role="region"]').text()).toContain('First assumption')
  })

  it('links the button and the region', () => {
    const wrapper = mount(Disclosure, { props: { summary: 'More' } })
    const button = wrapper.get('button')
    const region = wrapper.get('[role="region"]')

    expect(button.attributes('aria-controls')).toBe(region.attributes('id'))
    expect(region.attributes('aria-labelledby')).toBe(button.attributes('id'))
  })

  it('honours defaultOpen', () => {
    const wrapper = mount(Disclosure, { props: { summary: 'More', defaultOpen: true } })

    expect(wrapper.get('button').attributes('aria-expanded')).toBe('true')
  })
})

describe('EmptyState', () => {
  it('shows the title, the description and an action slot', () => {
    const wrapper = mount(EmptyState, {
      props: { title: 'No tasks match these filters', description: 'Try fewer filters.' },
      slots: { default: '<button type="button">Clear filters</button>' },
    })

    expect(wrapper.text()).toContain('No tasks match these filters')
    expect(wrapper.text()).toContain('Try fewer filters.')
    expect(wrapper.get('button').text()).toBe('Clear filters')
  })

  it('renders hostile text literally', () => {
    const wrapper = mount(EmptyState, { props: { title: '<script>alert(1)</script>' } })

    expect(wrapper.text()).toContain('<script>alert(1)</script>')
    expect(wrapper.find('script').exists()).toBe(false)
  })
})

describe('Spinner', () => {
  it('is a status region with its label', () => {
    const wrapper = mount(Spinner, { props: { label: 'Loading tasks…' } })

    expect(wrapper.get('[role="status"]').text()).toContain('Loading tasks…')
    expect(wrapper.get('svg').attributes('aria-hidden')).toBe('true')
  })

  it('has a default label', () => {
    const wrapper = mount(Spinner)

    expect(wrapper.text()).toBe('Loading…')
  })
})

describe('a modal opened from a button', () => {
  beforeEach(() => {
    vi.useRealTimers()
  })

  afterEach(() => {
    document.body.innerHTML = ''
  })

  it('returns the focus to its opener after Esc', async () => {
    const Host = defineComponent({
      components: { Modal, BaseButton },
      setup() {
        const open = ref(false)
        return { open }
      },
      render() {
        return h('div', [
          h(
            BaseButton,
            { id: 'opener', onClick: () => (this.open = true) },
            { default: () => 'Edit name' },
          ),
          h(
            Modal,
            {
              open: this.open,
              title: 'Your name',
              onClose: () => (this.open = false),
            },
            { default: () => h('input', { 'aria-label': 'Name' }) },
          ),
        ])
      },
    })

    const wrapper = mount(Host, { attachTo: document.body })
    const opener = document.getElementById('opener') as HTMLButtonElement
    opener.focus()
    opener.click()
    await nextTick()
    await nextTick()

    expect(document.activeElement?.getAttribute('aria-label')).toBe('Name')

    document
      .querySelector('[role="dialog"]')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))
    await nextTick()
    await nextTick()

    expect(document.activeElement).toBe(opener)
    wrapper.unmount()
  })
})
