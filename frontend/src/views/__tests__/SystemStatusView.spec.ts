import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SystemStatusView from '../SystemStatusView.vue'
import { checkHealth, type HealthResult } from '../../services/healthService'

vi.mock('../../services/healthService', () => ({
  checkHealth: vi.fn(),
}))

const checkHealthMock = vi.mocked(checkHealth)

const healthyResult: HealthResult = {
  state: 'healthy',
  httpStatus: 200,
  report: {
    status: 'Healthy',
    timestampUtc: '2026-12-08T10:00:00.000Z',
    checks: [{ name: 'postgres', status: 'Healthy', durationMs: 4.1, description: null }],
  },
}

const unhealthyResult: HealthResult = {
  state: 'unhealthy',
  httpStatus: 503,
  report: {
    status: 'Unhealthy',
    checks: [
      {
        name: 'postgres',
        status: 'Unhealthy',
        durationMs: 12.5,
        description: 'connection refused',
      },
    ],
  },
}

const unreachableResult: HealthResult = {
  state: 'unreachable',
  reason: 'network',
  message: 'Cannot reach API: the request failed.',
}

function mountView() {
  return mount(SystemStatusView)
}

describe('SystemStatusView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    checkHealthMock.mockReset()
  })

  it('shows the loading state while the request is pending', async () => {
    checkHealthMock.mockReturnValue(new Promise<HealthResult>(() => {}))
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('[data-testid="status-loading"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="retry-button"]').attributes('disabled')).toBeDefined()
    expect(wrapper.find('h1').text()).toBe('System status')
  })

  it('shows the healthy state and the checks', async () => {
    checkHealthMock.mockResolvedValue(healthyResult)
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('[data-testid="status-healthy"]').text()).toContain('Healthy')
    expect(wrapper.find('[data-testid="status-loading"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="check-postgres"]').text()).toContain('postgres: Healthy')
  })

  it('shows the unhealthy state with each check name, status and description', async () => {
    checkHealthMock.mockResolvedValue(unhealthyResult)
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('[data-testid="status-unhealthy"]').text()).toContain('Unhealthy')
    const check = wrapper.find('[data-testid="check-postgres"]')
    expect(check.text()).toContain('postgres')
    expect(check.text()).toContain('Unhealthy')
    expect(check.text()).toContain('connection refused')
  })

  it('shows the unreachable state with a retry button', async () => {
    checkHealthMock.mockResolvedValue(unreachableResult)
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('[data-testid="status-unreachable"]').text()).toContain(
      'Cannot reach API',
    )
    expect(wrapper.find('[data-testid="status-detail"]').text()).toContain('request failed')
    expect(wrapper.find('[data-testid="retry-button"]').exists()).toBe(true)
  })

  it('retries on button click and updates the state', async () => {
    checkHealthMock.mockResolvedValueOnce(unreachableResult).mockResolvedValueOnce(healthyResult)
    const wrapper = mountView()
    await flushPromises()
    expect(wrapper.find('[data-testid="status-unreachable"]').exists()).toBe(true)

    await wrapper.find('[data-testid="retry-button"]').trigger('click')
    await flushPromises()

    expect(checkHealthMock).toHaveBeenCalledTimes(2)
    expect(wrapper.find('[data-testid="status-healthy"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="status-unreachable"]').exists()).toBe(false)
  })

  it('renders the result region as a live region', async () => {
    checkHealthMock.mockResolvedValue(healthyResult)
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('[data-testid="status-region"]').attributes('aria-live')).toBe('polite')
  })

  it.each([
    ['healthy', healthyResult, 'success'],
    ['unhealthy', unhealthyResult, 'warning'],
    ['unreachable', unreachableResult, 'danger'],
  ])('tones the %s state pill', async (_name, result, tone) => {
    checkHealthMock.mockResolvedValue(result as HealthResult)
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('[data-testid="status-pill"]').attributes('data-tone')).toBe(tone)
  })

  // Mandatory 1: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    checkHealthMock.mockResolvedValue(healthyResult)
    document.documentElement.dataset.theme = theme
    try {
      const wrapper = mountView()
      await flushPromises()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="system-status-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="status-healthy"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
