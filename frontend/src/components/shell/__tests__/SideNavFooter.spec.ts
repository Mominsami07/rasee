import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { nextTick } from 'vue'
import SideNavFooter from '../SideNavFooter.vue'
import { useHealthStatusStore } from '../../../stores/healthStatus'
import { useProfileStore } from '../../../stores/profile'
import { USER_NAME_STORAGE_KEY } from '../../../stores/profile'
import { getAssistantStatus } from '../../../services/assistantApi'

vi.mock('../../../services/healthService', () => ({
  checkHealth: vi.fn(),
}))

vi.mock('../../../services/assistantApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/assistantApi')>()
  return { ...actual, getAssistantStatus: vi.fn() }
})

async function mountFooter() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const wrapper = mount(SideNavFooter, {
    props: { rail: false },
    global: { plugins: [pinia] },
    attachTo: document.body,
  })
  await flushPromises()
  return { wrapper, pinia }
}

describe('SideNavFooter', () => {
  beforeEach(() => {
    localStorage.clear()
    document.body.innerHTML = ''
    vi.clearAllMocks()
    vi.mocked(getAssistantStatus).mockResolvedValue({
      configured: true,
      model: 'subq-savant-1.4',
      reason: null,
    })
  })

  it('says "All systems calm" when the health check is ready', async () => {
    const { wrapper } = await mountFooter()
    const health = useHealthStatusStore()
    health.result = { state: 'healthy', httpStatus: 200, report: { status: 'Healthy' } }
    await nextTick()

    expect(wrapper.get('[data-testid="health-line"]').text()).toBe('All systems calm')
    expect(wrapper.get('[data-testid="health-line"]').classes()).not.toContain('text-danger')
  })

  it.each([
    ['unreachable', { state: 'unreachable', reason: 'network', message: 'down' }],
    ['unhealthy', { state: 'unhealthy', httpStatus: 503, report: null }],
  ])('says "API unreachable" when the API is %s', async (_name, result) => {
    const { wrapper } = await mountFooter()
    const health = useHealthStatusStore()
    // @ts-expect-error the union member is the one under test
    health.result = result
    await nextTick()

    const line = wrapper.get('[data-testid="health-line"]')
    expect(line.text()).toBe('API unreachable')
    expect(line.classes()).toContain('text-danger')
  })

  it('shows the model name of the assistant status', async () => {
    const { wrapper } = await mountFooter()

    expect(wrapper.get('[data-testid="model-name"]').text()).toContain('subq-savant-1.4')
  })

  it('shows no model line when the status fails', async () => {
    vi.mocked(getAssistantStatus).mockRejectedValue(new Error('down'))
    const { wrapper } = await mountFooter()

    expect(wrapper.find('[data-testid="model-name"]').exists()).toBe(false)
  })

  it('offers the theme switch', async () => {
    const { wrapper } = await mountFooter()

    const labels = wrapper.findAll('[data-testid="theme-switch"] button').map((b) => b.text())
    expect(labels).toEqual(['System', 'Periwinkle', 'Warm', 'Dark'])
  })

  it('saves the name from the modal and closes it', async () => {
    const { wrapper } = await mountFooter()
    const profile = useProfileStore()

    await wrapper.get('[data-testid="profile-button"]').trigger('click')
    await nextTick()
    const input = document.querySelector('#profile-name-input') as HTMLInputElement
    expect(input).not.toBeNull()

    input.value = '  Dana  '
    input.dispatchEvent(new Event('input'))
    await nextTick()
    ;(document.querySelector('[data-testid="save-name"]') as HTMLButtonElement).click()
    await nextTick()

    expect(profile.userName).toBe('Dana')
    expect(localStorage.getItem(USER_NAME_STORAGE_KEY)).toBe('Dana')
    expect(document.querySelector('[role="dialog"]')).toBeNull()
  })

  it('clears the name from the modal', async () => {
    localStorage.setItem(USER_NAME_STORAGE_KEY, 'Dana')
    const { wrapper } = await mountFooter()
    const profile = useProfileStore()
    expect(profile.userName).toBe('Dana')

    await wrapper.get('[data-testid="profile-button"]').trigger('click')
    await nextTick()
    ;(document.querySelector('[data-testid="clear-name"]') as HTMLButtonElement).click()
    await nextTick()

    expect(profile.userName).toBe('')
    expect(localStorage.getItem(USER_NAME_STORAGE_KEY)).toBeNull()
  })

  it('renders a hostile name literally', async () => {
    localStorage.setItem(USER_NAME_STORAGE_KEY, '<img src=x onerror=alert(1)>')
    const { wrapper } = await mountFooter()

    const button = wrapper.get('[data-testid="profile-button"]')
    expect(button.text()).toContain('<img src=x onerror=alert(1)>')
    expect(button.find('img').exists()).toBe(false)
  })
})
