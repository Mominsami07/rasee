import { beforeEach, describe, expect, it } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import NamePrompt from '../NamePrompt.vue'
import { USER_NAME_MAX_LENGTH, USER_NAME_STORAGE_KEY, useProfileStore } from '../../../stores/profile'

/** Short enough for the 40-character limit, still markup-shaped. */
const HOSTILE = '<img src=x onerror=alert(1)> <b>'

let pinia: ReturnType<typeof createPinia>

/** The key the card writes on "Not now" (design-tracking.md section 9). */
const NAME_PROMPT_DISMISSED_KEY = 'pe.namePromptDismissed'

function mountPrompt() {
  // One Pinia for the component and the assertions (the store is per app).
  return mount(NamePrompt, { global: { plugins: [pinia] } })
}

describe('NamePrompt', () => {
  beforeEach(() => {
    localStorage.clear()
    pinia = createPinia()
    setActivePinia(pinia)
  })

  it('asks for the name and saves it trimmed', async () => {
    const wrapper = mountPrompt()

    expect(wrapper.text()).toContain('What should Rasee call you?')

    await wrapper.find('[data-testid="name-prompt-input"]').setValue('  Alex  ')
    await wrapper.find('form').trigger('submit')

    expect(useProfileStore().userName).toBe('Alex')
    expect(localStorage.getItem(USER_NAME_STORAGE_KEY)).toBe('Alex')
    expect(wrapper.find('[data-testid="name-prompt"]').exists()).toBe(false)
  })

  it('hides the card for good on "Not now" (remembered in localStorage)', async () => {
    const wrapper = mountPrompt()

    await wrapper.find('[data-testid="name-prompt-dismiss"]').trigger('click')

    expect(localStorage.getItem(NAME_PROMPT_DISMISSED_KEY)).toBe('true')
    expect(wrapper.find('[data-testid="name-prompt"]').exists()).toBe(false)

    // A new mount on the same browser storage stays hidden, and no name was saved.
    const again = mountPrompt()
    expect(again.find('[data-testid="name-prompt"]').exists()).toBe(false)
    expect(useProfileStore().userName).toBe('')
  })

  it('renders a hostile name literally after saving', async () => {
    const wrapper = mountPrompt()

    await wrapper.find('[data-testid="name-prompt-input"]').setValue(HOSTILE)
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(useProfileStore().userName).toBe(HOSTILE)
    expect(HOSTILE.length).toBeLessThanOrEqual(USER_NAME_MAX_LENGTH)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('b').exists()).toBe(false)
  })
})
