import { describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import App from '../App.vue'
import { createAppRouter, placeholderModules } from '../router'

vi.mock('../services/healthService', () => ({
  checkHealth: vi.fn().mockResolvedValue({
    state: 'healthy',
    httpStatus: 200,
    report: { status: 'Healthy', checks: [] },
  }),
}))

// The Tasks views load from the API as soon as they are shown; keep the router test offline.
vi.mock('../services/tasksApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/tasksApi')>()
  return {
    ...actual,
    listTasks: vi.fn().mockResolvedValue({ items: [], page: 1, pageSize: 20, totalCount: 0 }),
  }
})

vi.mock('../services/categoriesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/categoriesApi')>()
  return { ...actual, listCategories: vi.fn().mockResolvedValue([]) }
})

// The assistant view reads its status and conversation list on mount.
vi.mock('../services/assistantApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/assistantApi')>()
  return {
    ...actual,
    getAssistantStatus: vi
      .fn()
      .mockResolvedValue({ configured: true, model: 'subq-savant-1.4', reason: null }),
    listConversations: vi.fn().mockResolvedValue([]),
  }
})

// The email views and the Google settings page load from the API as soon as they are shown.
vi.mock('../services/gmailApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/gmailApi')>()
  return {
    ...actual,
    listMessages: vi.fn().mockResolvedValue({ mode: 'fake', items: [], nextPageToken: null }),
    listDrafts: vi.fn().mockResolvedValue([]),
  }
})

// The calendar views load a window (and the proposals) as soon as they are shown.
vi.mock('../services/calendarApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/calendarApi')>()
  const emptyView = {
    mode: 'fake',
    timeZone: 'Europe/Berlin',
    from: '2026-03-29T00:00:00+01:00',
    to: '2026-03-30T00:00:00+02:00',
    events: [],
    conflicts: [],
  }
  return {
    ...actual,
    getDay: vi.fn().mockResolvedValue(emptyView),
    getWeek: vi.fn().mockResolvedValue(emptyView),
    listProposals: vi.fn().mockResolvedValue([]),
  }
})

vi.mock('../services/googleApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/googleApi')>()
  return {
    ...actual,
    getStatus: vi.fn().mockResolvedValue({
      mode: 'fake',
      connected: false,
      status: 'notConnected',
      accountEmail: null,
      scopes: [],
      reconnectReason: null,
      features: { gmail: true, calendar: true },
    }),
  }
})

// The dashboard reads its facts and latest plan as soon as it is shown.
vi.mock('../services/dashboardApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/dashboardApi')>()
  return {
    ...actual,
    getBriefing: vi.fn().mockResolvedValue({
      date: '2026-12-08',
      timeZone: 'Europe/Berlin',
      generatedAt: '2026-12-08T09:00:00+01:00',
      tasks: {
        sections: { overdue: [], dueToday: [], highPriority: [], inProgress: [] },
        counts: { overdue: 0, dueToday: 0, open: 0 },
      },
      calendar: { state: 'notConnected', events: [], busy: [], allDayEventCount: 0, freeSlots: [] },
    }),
    getSummary: vi.fn().mockResolvedValue({
      date: '2026-12-08',
      timeZone: 'Europe/Berlin',
      generatedAt: '2026-12-08T09:00:00+01:00',
      completed: [],
      created: [],
      stillOverdue: [],
      calendar: { state: 'notConnected', eventCount: 0, busyMinutes: 0 },
    }),
    getLatestPlan: vi.fn().mockResolvedValue(null),
  }
})

async function mountAt(path: string) {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(App, {
    global: { plugins: [router, createPinia()] },
  })
  await flushPromises()
  return { wrapper, router }
}

describe('AppShell and navigation', () => {
  it('renders the eight navigation links of the sidebar', async () => {
    const { wrapper } = await mountAt('/')

    const links = wrapper.findAll('nav[aria-label="Main navigation"] a')
    expect(links.map((link) => link.text())).toEqual([
      'Dashboard',
      'Tasks',
      'Assistant',
      'Email',
      'Calendar',
      'Memory',
      'Google',
      'System status',
    ])
    expect(links.map((link) => link.attributes('href'))).toEqual([
      '/dashboard',
      '/tasks',
      '/assistant',
      '/email',
      '/calendar',
      '/memory',
      '/settings/google',
      '/',
    ])
  })

  it('shows the status page at /', async () => {
    const { wrapper } = await mountAt('/')
    expect(wrapper.find('h1').text()).toBe('System status')
  })

  it('shows the task list at /tasks (not a placeholder any more)', async () => {
    const { wrapper } = await mountAt('/tasks')
    expect(wrapper.find('h1').text()).toBe('Tasks')
    expect(wrapper.text()).not.toContain('comes in a later sprint')
  })

  it('shows the assistant at /assistant (not a placeholder any more)', async () => {
    const { wrapper } = await mountAt('/assistant')
    expect(wrapper.find('h1').text()).toBe('Assistant')
    expect(wrapper.text()).not.toContain('comes in a later sprint')
  })

  it('shows the email inbox at /email (not a placeholder any more)', async () => {
    const { wrapper } = await mountAt('/email')
    expect(wrapper.find('h1').text()).toBe('Email')
    expect(wrapper.text()).not.toContain('comes in a later sprint')
  })

  it('shows the calendar at /calendar (not a placeholder any more)', async () => {
    const { wrapper } = await mountAt('/calendar')
    expect(wrapper.find('h1').text()).toBe('Calendar')
    expect(wrapper.text()).not.toContain('comes in a later sprint')
  })

  it('shows the dashboard at /dashboard (not a placeholder any more)', async () => {
    const { wrapper } = await mountAt('/dashboard')
    // R-02: the page heading is the greeting (no name set -> no comma).
    expect(wrapper.find('h1').text()).toMatch(/^Good (morning|afternoon|evening)\.$/)
    expect(wrapper.text()).toContain('From your data')
    expect(wrapper.text()).not.toContain('comes in a later sprint')
  })

  it.each(placeholderModules.map((module) => [module.path, module.title] as const))(
    'renders the %s placeholder',
    async (path, title) => {
      const { wrapper } = await mountAt(path)
      expect(wrapper.find('h1').text()).toBe(title)
      expect(wrapper.text()).toContain('comes in a later sprint')
    },
  )

  // Every route of the app renders inside the shell (design-tracking.md 2): the sidebar with
  // the eight items is present on each page. One concrete path per route record.
  const everyRoute = [
    '/',
    '/dashboard',
    '/tasks',
    '/tasks/new',
    '/tasks/categories',
    '/tasks/1/edit',
    '/assistant',
    '/assistant/conv1',
    '/email',
    '/email/drafts',
    '/email/msg1',
    '/settings/google',
    '/calendar',
    '/calendar/events/evt1',
    '/calendar/proposals',
    '/calendar/proposals/33333333-3333-3333-3333-333333333333',
    '/memory',
  ]

  it.each(everyRoute)('renders the shell around the %s route', async (path) => {
    const { wrapper } = await mountAt(path)

    const links = wrapper.findAll('nav[aria-label="Main navigation"] a')
    expect(links).toHaveLength(8)
    expect(wrapper.find('main').exists()).toBe(true)
  })
})
