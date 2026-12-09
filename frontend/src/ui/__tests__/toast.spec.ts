import { afterEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { nextTick } from 'vue'
import Toast from '../Toast.vue'
import { resetToasts, useToast } from '../useToast'

describe('Toast and useToast', () => {
  afterEach(() => {
    resetToasts()
    vi.useRealTimers()
  })

  it('renders nothing without messages', () => {
    const wrapper = mount(Toast)

    expect(wrapper.findAll('[data-testid="toast"]')).toHaveLength(0)
    expect(wrapper.get('[role="region"]').attributes('aria-label')).toBe('Notifications')
  })

  it('shows a message and its tone, then removes it on dismiss', async () => {
    vi.useFakeTimers()
    const wrapper = mount(Toast)
    useToast().show('Task deleted', 'success')
    await nextTick()

    const toast = wrapper.get('[data-testid="toast"]')
    expect(toast.text()).toContain('Task deleted')
    expect(toast.classes()).toContain('bg-success-soft')
    expect(toast.attributes('role')).toBe('status')

    await toast.get('button[aria-label="Dismiss"]').trigger('click')
    expect(wrapper.findAll('[data-testid="toast"]')).toHaveLength(0)
  })

  it('removes a message after its duration', async () => {
    vi.useFakeTimers()
    const wrapper = mount(Toast)
    useToast().show('Saved', 'neutral', 1000)
    await nextTick()
    expect(wrapper.findAll('[data-testid="toast"]')).toHaveLength(1)

    vi.advanceTimersByTime(1000)
    await nextTick()
    expect(wrapper.findAll('[data-testid="toast"]')).toHaveLength(0)
  })

  it('renders hostile text literally', async () => {
    const wrapper = mount(Toast)
    useToast().show('<img src=x onerror=alert(1)>', 'danger')
    await nextTick()

    expect(wrapper.get('[data-testid="toast"]').text()).toContain('<img src=x onerror=alert(1)>')
    expect(wrapper.find('img').exists()).toBe(false)
  })
})
