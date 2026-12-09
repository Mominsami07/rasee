import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import GoogleSettingsView from '../GoogleSettingsView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import { disconnect, getStatus, startConnect, type GoogleStatus } from '../../../services/googleApi'
import { navigateToConsent } from '../../../email/emailView'

vi.mock('../../../services/googleApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/googleApi')>()
  return {
    ...actual,
    getStatus: vi.fn(),
    startConnect: vi.fn(),
    disconnect: vi.fn(),
  }
})

vi.mock('../../../email/emailView', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../email/emailView')>()
  return { ...actual, navigateToConsent: vi.fn() }
})

const connected: GoogleStatus = {
  mode: 'live',
  connected: true,
  status: 'connected',
  accountEmail: 'owner@example.com',
  scopes: [
    'https://www.googleapis.com/auth/gmail.readonly',
    'https://www.googleapis.com/auth/gmail.compose',
  ],
  reconnectReason: null,
  features: { gmail: true, calendar: true },
}

const reconnect: GoogleStatus = {
  mode: 'live',
  connected: false,
  status: 'reconnectNeeded',
  accountEmail: 'owner@example.com',
  scopes: ['https://www.googleapis.com/auth/gmail.readonly'],
  reconnectReason: 'Google no longer accepts the stored authorization.',
  features: { gmail: true, calendar: false },
}

async function mountAt(path: string) {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(GoogleSettingsView, {
    global: { plugins: [router, createPinia()] },
  })
  await flushPromises()
  return { wrapper, router }
}

describe('GoogleSettingsView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(getStatus).mockResolvedValue(connected)
  })

  it.each([
    ['connected', 'Google is connected.'],
    ['denied', 'You refused access'],
    ['invalid_state', 'no longer valid'],
    ['error', 'could not be connected'],
  ])('shows a plain message for ?result=%s and removes the query', async (word, expected) => {
    const { wrapper, router } = await mountAt(`/settings/google?result=${word}`)

    expect(wrapper.find('[data-testid="google-result"]').text()).toContain(expected)
    await flushPromises()
    expect(router.currentRoute.value.query.result).toBeUndefined()
  })

  it('shows the mode, connection, account, scopes and reconnect reason', async () => {
    vi.mocked(getStatus).mockResolvedValue(reconnect)
    const { wrapper } = await mountAt('/settings/google')

    expect(wrapper.find('[data-testid="google-mode"]').text()).toContain('Live')
    expect(wrapper.find('[data-testid="google-connection"]').text()).toBe('Reconnect needed')
    expect(wrapper.find('[data-testid="google-account"]').text()).toBe('owner@example.com')
    expect(wrapper.find('[data-testid="google-scopes"]').text()).toContain('gmail.readonly')
    expect(wrapper.find('[data-testid="google-reconnect"]').text()).toContain(
      'no longer accepts the stored authorization',
    )
  })

  it('names the demo mode when there is no Google client', async () => {
    vi.mocked(getStatus).mockResolvedValue({
      mode: 'fake',
      connected: false,
      status: 'notConnected',
      accountEmail: null,
      scopes: [],
      reconnectReason: null,
      features: { gmail: true, calendar: true },
    })
    const { wrapper } = await mountAt('/settings/google')

    expect(wrapper.find('[data-testid="google-mode"]').text()).toContain('Demo')
    expect(wrapper.find('[data-testid="google-connect"]').attributes('disabled')).toBeDefined()
  })

  it('navigates to the consent URL returned by the server', async () => {
    vi.mocked(startConnect).mockResolvedValue({
      authorizationUrl: 'https://accounts.google.com/o/oauth2/v2/auth?client_id=x&state=y',
    })
    const { wrapper } = await mountAt('/settings/google')

    await wrapper.find('[data-testid="google-connect"]').trigger('click')
    await flushPromises()

    expect(startConnect).toHaveBeenCalledTimes(1)
    expect(navigateToConsent).toHaveBeenCalledWith(
      'https://accounts.google.com/o/oauth2/v2/auth?client_id=x&state=y',
    )
  })

  it('does not navigate when the authorization URL is not Google', async () => {
    vi.mocked(startConnect).mockResolvedValue({ authorizationUrl: 'https://evil.example.com/consent' })
    const { wrapper } = await mountAt('/settings/google')

    await wrapper.find('[data-testid="google-connect"]').trigger('click')
    await flushPromises()

    expect(navigateToConsent).not.toHaveBeenCalled()
    expect(wrapper.find('[data-testid="connect-error"]').text()).toContain('unexpected authorization address')
  })

  it('keeps the 409 of fake mode as an error and does not navigate', async () => {
    vi.mocked(startConnect).mockRejectedValue(
      new ApiError('Google is not configured.', { status: 409 }),
    )
    const { wrapper } = await mountAt('/settings/google')

    await wrapper.find('[data-testid="google-connect"]').trigger('click')
    await flushPromises()

    expect(navigateToConsent).not.toHaveBeenCalled()
    expect(wrapper.find('[data-testid="google-error"]').text()).toContain('Google is not configured.')
  })

  it('shows which features the granted scopes allow', async () => {
    vi.mocked(getStatus).mockResolvedValue({
      ...connected,
      features: { gmail: true, calendar: false },
    })
    const { wrapper } = await mountAt('/settings/google')

    expect(wrapper.find('[data-testid="google-feature-gmail"]').text()).toBe('Gmail: allowed')
    expect(wrapper.find('[data-testid="google-feature-calendar"]').text()).toBe('Calendar: not allowed')
  })

  it('offers a reconnect for Calendar when it is not allowed, and runs the same connect flow', async () => {
    vi.mocked(getStatus).mockResolvedValue({
      ...connected,
      features: { gmail: true, calendar: false },
    })
    vi.mocked(startConnect).mockResolvedValue({
      authorizationUrl: 'https://accounts.google.com/o/oauth2/v2/auth?client_id=x&include_granted_scopes=true',
    })
    const { wrapper } = await mountAt('/settings/google')

    const reconnectButton = wrapper.find('[data-testid="google-reconnect-calendar"]')
    expect(reconnectButton.text()).toBe('Reconnect to allow Calendar')

    await reconnectButton.trigger('click')
    await flushPromises()

    expect(startConnect).toHaveBeenCalledTimes(1)
    expect(navigateToConsent).toHaveBeenCalledWith(
      'https://accounts.google.com/o/oauth2/v2/auth?client_id=x&include_granted_scopes=true',
    )
  })

  it('shows no Calendar reconnect when Calendar is already allowed', async () => {
    const { wrapper } = await mountAt('/settings/google')

    expect(wrapper.find('[data-testid="google-feature-calendar"]').text()).toBe('Calendar: allowed')
    expect(wrapper.find('[data-testid="google-reconnect-calendar"]').exists()).toBe(false)
  })

  it('needs a confirmation before disconnecting', async () => {
    vi.mocked(disconnect).mockResolvedValue(undefined)
    const { wrapper } = await mountAt('/settings/google')

    await wrapper.find('[data-testid="google-disconnect"]').trigger('click')
    expect(wrapper.find('[data-testid="disconnect-confirmation"]').exists()).toBe(true)
    expect(disconnect).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="disconnect-cancel"]').trigger('click')
    expect(wrapper.find('[data-testid="disconnect-confirmation"]').exists()).toBe(false)
    expect(disconnect).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="google-disconnect"]').trigger('click')
    await wrapper.find('[data-testid="disconnect-confirm"]').trigger('click')
    await flushPromises()

    expect(disconnect).toHaveBeenCalledTimes(1)
  })

  it.each([
    ['connected', connected, 'success'],
    ['reconnectNeeded', reconnect, 'warning'],
    [
      'notConnected',
      {
        mode: 'live',
        connected: false,
        status: 'notConnected',
        accountEmail: null,
        scopes: [],
        reconnectReason: null,
        features: { gmail: false, calendar: false },
      },
      'muted',
    ],
  ] as const)('tones the connection pill for %s', async (_name, status, tone) => {
    vi.mocked(getStatus).mockResolvedValue(status as GoogleStatus)
    const { wrapper } = await mountAt('/settings/google')

    expect(wrapper.find('[data-testid="google-connection-pill"]').attributes('data-tone')).toBe(tone)
  })

  // Mandatory 1: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const { wrapper } = await mountAt('/settings/google')

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="google-settings-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="google-status"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
