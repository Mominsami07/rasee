import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import ThemeSwitch from '../ThemeSwitch.vue'
import { THEME_STORAGE_KEY, useThemeStore } from '../../../stores/theme'

describe('ThemeSwitch', () => {
  beforeEach(() => {
    localStorage.clear()
    document.documentElement.removeAttribute('data-theme')
    setActivePinia(createPinia())
  })

  it('offers System, Periwinkle, Warm and Dark', () => {
    const wrapper = mount(ThemeSwitch, { global: { plugins: [setActivePinia(createPinia())] } })

    const labels = wrapper.findAll('button').map((button) => button.text())
    expect(labels).toEqual(['System', 'Periwinkle', 'Warm', 'Dark'])
  })

  it('marks the current choice and changes the theme when an option is clicked', async () => {
    const pinia = createPinia()
    setActivePinia(pinia)
    const theme = useThemeStore()
    const wrapper = mount(ThemeSwitch, { global: { plugins: [pinia] } })

    expect(wrapper.findAll('button')[0].attributes('aria-pressed')).toBe('true')

    await wrapper.findAll('button')[3].trigger('click')

    expect(theme.choice).toBe('dark')
    expect(document.documentElement.dataset.theme).toBe('dark')
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark')
    expect(wrapper.findAll('button')[3].attributes('aria-pressed')).toBe('true')
  })

  it('compact: names the current theme and changes it from the menu', async () => {
    const pinia = createPinia()
    setActivePinia(pinia)
    const theme = useThemeStore()
    const wrapper = mount(ThemeSwitch, {
      props: { compact: true },
      global: { plugins: [pinia] },
    })

    const button = wrapper.get('[data-testid="theme-switch-compact-button"]')
    expect(button.attributes('aria-label')).toBe('Theme: System')
    expect(wrapper.find('[data-testid="theme-switch-compact-menu"]').exists()).toBe(false)

    await button.trigger('click')
    const options = wrapper.findAll('[role="menuitemradio"]')
    expect(options.map((option) => option.text().replace('✓', '').trim())).toEqual([
      'System',
      'Periwinkle',
      'Warm',
      'Dark',
    ])

    await options[3].trigger('click')

    expect(theme.choice).toBe('dark')
    expect(document.documentElement.dataset.theme).toBe('dark')
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark')
    expect(wrapper.get('[data-testid="theme-switch-compact-button"]').attributes('aria-label')).toBe(
      'Theme: Dark',
    )
    expect(wrapper.find('[data-testid="theme-switch-compact-menu"]').exists()).toBe(false)
  })
})
