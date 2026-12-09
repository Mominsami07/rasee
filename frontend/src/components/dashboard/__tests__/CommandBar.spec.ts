import { afterEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import CommandBar from '../CommandBar.vue'

const HOSTILE = '<img src=x onerror=alert(1)> <script>alert(2)</script>'

function mountBar(props: Record<string, unknown> = {}) {
  return mount(CommandBar, {
    props,
    attachTo: document.body,
  })
}

describe('CommandBar', () => {
  afterEach(() => {
    document.body.innerHTML = ''
  })

  it('shows the placeholder of the reference', () => {
    const wrapper = mountBar()

    expect(wrapper.find('[data-testid="command-input"]').attributes('placeholder')).toBe(
      'Ask the assistant to plan, draft or reschedule…',
    )
    wrapper.unmount()
  })

  // Mandatory 6: Ctrl+K (and Cmd+K) focuses the input.
  it.each([
    ['ctrl', { key: 'k', ctrlKey: true }],
    ['meta', { key: 'k', metaKey: true }],
  ])('%s+K focuses the input', async (_name, event) => {
    const wrapper = mountBar()

    expect(document.activeElement).not.toBe(wrapper.find('[data-testid="command-input"]').element)
    window.dispatchEvent(new KeyboardEvent('keydown', { ...event, bubbles: true }))
    await wrapper.vm.$nextTick()

    expect(document.activeElement).toBe(wrapper.find('[data-testid="command-input"]').element)
    wrapper.unmount()
  })

  // Mandatory 6: Enter submits the text.
  it('emits the text on Enter', async () => {
    const wrapper = mountBar()

    const input = wrapper.find('[data-testid="command-input"]')
    await input.setValue('  Plan my day  ')
    await wrapper.find('form').trigger('submit')

    expect(wrapper.emitted('submit')).toEqual([['Plan my day']])
    wrapper.unmount()
  })

  // Mandatory 6: an empty input does nothing.
  it('does nothing on an empty input', async () => {
    const wrapper = mountBar()

    await wrapper.find('[data-testid="command-input"]').setValue('   ')
    await wrapper.find('form').trigger('submit')

    expect(wrapper.emitted('submit')).toBeUndefined()
    wrapper.unmount()
  })

  // Mandatory 6: disabled while sending.
  it('disables the input and the send button while sending', () => {
    const wrapper = mountBar({ sending: true })

    expect(wrapper.find('[data-testid="command-input"]').attributes('disabled')).toBeDefined()
    expect(wrapper.find('[data-testid="command-send"]').attributes('disabled')).toBeDefined()
    expect(wrapper.find('[data-testid="command-sending"]').exists()).toBe(true)
    wrapper.unmount()
  })

  // Mandatory 6: the error is inline.
  it('shows the error inline', () => {
    const wrapper = mountBar({ error: 'The API is down.' })

    expect(wrapper.find('[data-testid="command-error"]').text()).toBe('The API is down.')
    wrapper.unmount()
  })

  it('renders a hostile draft literally', async () => {
    const wrapper = mountBar()

    await wrapper.find('[data-testid="command-input"]').setValue(HOSTILE)

    expect((wrapper.find('[data-testid="command-input"]').element as HTMLInputElement).value).toBe(HOSTILE)
    expect(wrapper.find('img').exists()).toBe(false)
    wrapper.unmount()
  })
})
