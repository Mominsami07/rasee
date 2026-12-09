import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia, setActivePinia } from 'pinia'
import SideNav from '../SideNav.vue'
import { isActivePath } from '../navPaths'
import { createAppRouter } from '../../../router'
import { useShellStore } from '../../../stores/shell'

async function mountNav(path: string, props: { rail?: boolean; showToggle?: boolean } = {}) {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  return mount(SideNav, {
    props: { rail: props.rail ?? false, showToggle: props.showToggle ?? true },
    global: { plugins: [router, pinia] },
  })
}

describe('SideNav', () => {
  beforeEach(() => {
    localStorage.clear()
  })

  it('links to Memory right after Calendar', async () => {
    const wrapper = await mountNav('/')
    const links = wrapper.findAll('a')

    const labels = links.map((link) => link.text())
    const memoryIndex = labels.indexOf('Memory')
    expect(memoryIndex).toBeGreaterThan(-1)
    expect(labels[memoryIndex - 1]).toBe('Calendar')
    expect(links[memoryIndex].attributes('href')).toBe('/memory')
  })

  it('marks the Memory link as the active page', async () => {
    const wrapper = await mountNav('/memory')

    const memory = wrapper.findAll('a').find((link) => link.text() === 'Memory')
    expect(memory?.attributes('aria-current')).toBe('page')
    expect(memory?.classes()).toContain('bg-primary-soft')
    expect(memory?.classes()).toContain('text-primary')
  })

  it('renders the eight items with their routes in order', async () => {
    const wrapper = await mountNav('/dashboard')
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

  it('shows the brand: logo, Rasee and Personal agent', async () => {
    const wrapper = await mountNav('/')

    expect(wrapper.find('[data-testid="brand-logo"]').exists()).toBe(true)
    expect(wrapper.get('[data-testid="brand-text"]').text()).toContain('Rasee')
    expect(wrapper.get('[data-testid="brand-text"]').text()).toContain('Personal agent')
  })

  it('keeps a section active on its sub-pages, but not System status everywhere', async () => {
    const tasks = await mountNav('/tasks/5/edit')
    expect(tasks.find('[data-nav="tasks"]').attributes('aria-current')).toBe('page')
    expect(tasks.find('[data-nav="status"]').attributes('aria-current')).toBeUndefined()

    const root = await mountNav('/')
    expect(root.find('[data-nav="status"]').attributes('aria-current')).toBe('page')
    expect(root.find('[data-nav="dashboard"]').attributes('aria-current')).toBeUndefined()
  })

  it('hides the badges at 0 and shows the overdue and important counts', async () => {
    const wrapper = await mountNav('/')
    expect(wrapper.find('[data-badge="tasks"]').exists()).toBe(false)
    expect(wrapper.find('[data-badge="email"]').exists()).toBe(false)

    const shell = useShellStore()
    shell.overdue = 3
    shell.importantMail = 2
    await wrapper.vm.$nextTick()

    expect(wrapper.get('[data-badge="tasks"]').text()).toBe('3')
    expect(wrapper.get('[data-badge="tasks"]').attributes('aria-label')).toBe('3 overdue')
    expect(wrapper.get('[data-badge="email"]').text()).toBe('2')
    expect(wrapper.get('[data-badge="email"]').attributes('aria-label')).toBe('2 important')
  })

  it('labels items with aria-label and title in rail mode', async () => {
    const wrapper = await mountNav('/', { rail: true })
    const link = wrapper.find('[data-nav="calendar"]')

    expect(link.attributes('aria-label')).toBe('Calendar')
    expect(link.attributes('title')).toBe('Calendar')
    expect(link.classes()).toContain('w-11')
    expect(wrapper.find('[data-testid="brand-text"]').exists()).toBe(false)
  })

  it('has no aria-label in the labelled mode (the visible text names the link)', async () => {
    const wrapper = await mountNav('/')

    expect(wrapper.find('[data-nav="calendar"]').attributes('aria-label')).toBeUndefined()
  })

  it('emits toggle from the collapse button, whose label follows the mode', async () => {
    const labelled = await mountNav('/')
    await labelled.get('button[aria-label="Collapse navigation"]').trigger('click')
    expect(labelled.emitted('toggle')).toHaveLength(1)

    const rail = await mountNav('/', { rail: true })
    expect(rail.find('button[aria-label="Expand navigation"]').exists()).toBe(true)

    const bare = await mountNav('/', { showToggle: false })
    expect(bare.find('[aria-label="Collapse navigation"]').exists()).toBe(false)
  })
})

describe('isActivePath', () => {
  it('matches a section and its sub-pages, and "/" only exactly', () => {
    expect(isActivePath('/tasks', '/tasks')).toBe(true)
    expect(isActivePath('/tasks/5/edit', '/tasks')).toBe(true)
    expect(isActivePath('/tasksomething', '/tasks')).toBe(false)
    expect(isActivePath('/', '/')).toBe(true)
    expect(isActivePath('/dashboard', '/')).toBe(false)
  })
})
