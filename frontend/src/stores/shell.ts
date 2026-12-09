import { ref } from 'vue'
import { defineStore } from 'pinia'
import { getBriefing } from '../services/dashboardApi'
import { listMessages } from '../services/gmailApi'
import { readStoredString, writeStoredString } from './storage'

export const NAV_COLLAPSED_STORAGE_KEY = 'pe.navCollapsed'

/**
 * The shell store: the sidebar state and the navigation badges
 * (design-tracking.md sections 4.5 and 5.7).
 *
 * - The Tasks badge is the overdue count of today's briefing.
 * - The Email badge is the number of important messages in the first inbox page.
 * - A failed request (or a not-connected Gmail) leaves the badge at 0, so it is hidden:
 *   a badge never claims data it could not read.
 */
export const useShellStore = defineStore('shell', () => {
  const collapsed = ref<boolean>(readStoredString(NAV_COLLAPSED_STORAGE_KEY) === 'true')
  const overdue = ref(0)
  const importantMail = ref(0)
  const refreshing = ref(false)

  function setCollapsed(next: boolean): void {
    collapsed.value = next
    writeStoredString(NAV_COLLAPSED_STORAGE_KEY, next ? 'true' : 'false')
  }

  function toggleCollapsed(): void {
    setCollapsed(!collapsed.value)
  }

  /** Reloads both badge counts; each one fails on its own (0 on failure). */
  async function refreshBadges(): Promise<void> {
    if (refreshing.value) {
      return
    }
    refreshing.value = true
    try {
      const [briefing, inbox] = await Promise.allSettled([
        getBriefing(null),
        listMessages({ label: 'INBOX', max: 20 }),
      ])

      overdue.value =
        briefing.status === 'fulfilled' ? briefing.value.tasks.counts.overdue : 0

      importantMail.value =
        inbox.status === 'fulfilled'
          ? inbox.value.items.filter((item) => item.importance.level === 'high').length
          : 0
    } finally {
      refreshing.value = false
    }
  }

  return { collapsed, overdue, importantMail, refreshing, setCollapsed, toggleCollapsed, refreshBadges }
})
