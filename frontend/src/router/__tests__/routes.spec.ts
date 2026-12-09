import { describe, expect, it } from 'vitest'
import { createMemoryHistory } from 'vue-router'
import { createAppRouter, placeholderModules, routes } from '../../router'
import DashboardView from '../../views/dashboard/DashboardView.vue'
import PlaceholderView from '../../views/PlaceholderView.vue'

describe('email and Google routes', () => {
  it.each([
    ['/email', 'email'],
    ['/email/msg1', 'email-message'],
    ['/email/drafts', 'email-drafts'],
    ['/settings/google', 'google-settings'],
    ['/calendar', 'calendar'],
    ['/calendar/events/evt1', 'calendar-event'],
    ['/calendar/proposals', 'calendar-proposals'],
    ['/calendar/proposals/33333333-3333-3333-3333-333333333333', 'calendar-proposal'],
    ['/dashboard', 'dashboard'],
    ['/memory', 'memory'],
  ])('%s resolves to the %s route', async (path, name) => {
    const router = createAppRouter(createMemoryHistory())
    await router.push(path)
    await router.isReady()

    expect(router.currentRoute.value.name).toBe(name)
  })

  it('/email is no longer a placeholder', () => {
    const paths = placeholderModules.map((module) => module.path)

    expect(paths).not.toContain('/email')
  })

  it('/calendar is no longer a placeholder', () => {
    const paths = placeholderModules.map((module) => module.path)

    expect(paths).not.toContain('/calendar')
  })

  it('/dashboard is the real view, not the placeholder', async () => {
    const paths = placeholderModules.map((module) => module.path)
    expect(paths).not.toContain('/dashboard')

    const router = createAppRouter(createMemoryHistory())
    await router.push('/dashboard')
    await router.isReady()

    const record = router.currentRoute.value.matched[0]
    expect(router.currentRoute.value.name).toBe('dashboard')
    expect(record?.components?.default).toBe(DashboardView)
    expect(routes.some((route) => route.component === PlaceholderView)).toBe(false)
  })
})
