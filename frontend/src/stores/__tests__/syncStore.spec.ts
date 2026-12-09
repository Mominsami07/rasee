import { beforeEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import { useRefetchOnStale, useSyncStore } from '../sync'

function host(domain: 'tasks' | 'plan' | 'calendar' | 'memory' | 'proposals', refetch: () => void) {
  return defineComponent({
    setup() {
      useRefetchOnStale(domain, refetch)
      return () => h('div')
    },
  })
}

describe('sync store', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('marks several domains stale at once and clears them one by one', () => {
    const store = useSyncStore()

    store.markStale('tasks', 'plan')

    expect(store.isStale('tasks')).toBe(true)
    expect(store.isStale('plan')).toBe(true)
    expect(store.isStale('calendar')).toBe(false)

    store.clear('tasks')
    expect(store.isStale('tasks')).toBe(false)
    expect(store.isStale('plan')).toBe(true)
  })

  it('marks nothing when called without a domain', () => {
    const store = useSyncStore()

    store.markStale()

    expect(store.isStale('tasks')).toBe(false)
  })
})

describe('useRefetchOnStale', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('refetches on mount only when the domain is stale, then clears it', async () => {
    const sync = useSyncStore()
    sync.markStale('tasks')
    const calls: string[] = []

    mount(host('tasks', () => calls.push('tasks')))
    mount(host('plan', () => calls.push('plan')))

    expect(calls).toEqual(['tasks'])
    expect(sync.isStale('tasks')).toBe(false)
  })

  it('refetches on window focus while stale, and not when it is clean', async () => {
    const sync = useSyncStore()
    const calls: string[] = []
    mount(host('calendar', () => calls.push('calendar')))

    window.dispatchEvent(new Event('focus'))
    expect(calls).toEqual([])

    sync.markStale('calendar')
    window.dispatchEvent(new Event('focus'))
    expect(calls).toEqual(['calendar'])

    // Cleared by the refetch: a second focus does not call it again.
    window.dispatchEvent(new Event('focus'))
    expect(calls).toEqual(['calendar'])
  })

  it('stops listening after unmount', () => {
    const sync = useSyncStore()
    const calls: string[] = []
    const wrapper = mount(host('memory', () => calls.push('memory')))
    wrapper.unmount()

    sync.markStale('memory')
    window.dispatchEvent(new Event('focus'))

    expect(calls).toEqual([])
  })
})
