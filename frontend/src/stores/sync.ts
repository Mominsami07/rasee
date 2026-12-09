import { onBeforeUnmount, onMounted, ref } from 'vue'
import { defineStore } from 'pinia'

/** The data domains whose server state can become stale after a write. */
export type SyncDomain = 'tasks' | 'plan' | 'calendar' | 'memory' | 'proposals'

export const SYNC_DOMAINS: SyncDomain[] = ['tasks', 'plan', 'calendar', 'memory', 'proposals']

/**
 * The sync store (design-tracking.md section 5): a store that changed server data marks its
 * domains stale; views refetch a stale domain when they are entered and when the window gets
 * focus again. There is no polling and no websocket: one user, one machine.
 */
export const useSyncStore = defineStore('sync', () => {
  const stale = ref<Record<SyncDomain, boolean>>({
    tasks: false,
    plan: false,
    calendar: false,
    memory: false,
    proposals: false,
  })

  function markStale(...domains: SyncDomain[]): void {
    if (domains.length === 0) {
      return
    }
    const next = { ...stale.value }
    for (const domain of domains) {
      next[domain] = true
    }
    stale.value = next
  }

  function isStale(domain: SyncDomain): boolean {
    return stale.value[domain]
  }

  function clear(domain: SyncDomain): void {
    if (!stale.value[domain]) {
      return
    }
    stale.value = { ...stale.value, [domain]: false }
  }

  /** Clears every domain (a test or a full reload of the app state). */
  function clearAll(): void {
    stale.value = {
      tasks: false,
      plan: false,
      calendar: false,
      memory: false,
      proposals: false,
    }
  }

  return { stale, markStale, isStale, clear, clearAll }
})

/**
 * Runs `refetch` when the component mounts on a stale domain, and again whenever the window
 * gains focus while the domain is stale. The domain is cleared before the call, so a failing
 * refetch is not retried in a loop; a new write marks it stale again.
 *
 * Must be called from a component's setup (it registers lifecycle hooks).
 */
export function useRefetchOnStale(domain: SyncDomain, refetch: () => unknown): void {
  const sync = useSyncStore()

  function runIfStale(): void {
    if (!sync.isStale(domain)) {
      return
    }
    sync.clear(domain)
    void refetch()
  }

  function onFocus(): void {
    runIfStale()
  }

  onMounted(() => {
    runIfStale()
    if (typeof window !== 'undefined') {
      window.addEventListener('focus', onFocus)
    }
  })

  onBeforeUnmount(() => {
    if (typeof window !== 'undefined') {
      window.removeEventListener('focus', onFocus)
    }
  })
}
