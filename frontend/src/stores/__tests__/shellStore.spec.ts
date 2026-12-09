import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { getBriefing } from '../../services/dashboardApi'
import { listMessages } from '../../services/gmailApi'
import { NAV_COLLAPSED_STORAGE_KEY, useShellStore } from '../shell'

vi.mock('../../services/dashboardApi', () => ({
  getBriefing: vi.fn(),
}))

vi.mock('../../services/gmailApi', () => ({
  listMessages: vi.fn(),
}))

function briefing(overdue: number) {
  return {
    date: '2026-12-09',
    timeZone: 'Europe/Paris',
    generatedAt: '2026-12-09T08:00:00+01:00',
    tasks: {
      sections: { overdue: [], dueToday: [], highPriority: [], inProgress: [] },
      counts: { overdue, dueToday: 0, open: overdue },
    },
    calendar: { state: 'ok' as const, events: [], busy: [], allDayEventCount: 0, freeSlots: [] },
  }
}

function mail(id: string, level: 'high' | 'normal' | 'low') {
  return {
    id,
    threadId: id,
    from: { name: '', address: 'a@example.com' },
    subject: id,
    date: '2026-12-09T08:00:00Z',
    snippet: '',
    labels: [],
    unread: false,
    importance: { level, reasons: [] },
  }
}

describe('shell store', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('counts the overdue tasks and the important messages of the first inbox page', async () => {
    vi.mocked(getBriefing).mockResolvedValue(briefing(3))
    vi.mocked(listMessages).mockResolvedValue({
      mode: 'fake',
      items: [mail('a', 'high'), mail('b', 'normal'), mail('c', 'high')],
      nextPageToken: null,
    })
    const store = useShellStore()

    await store.refreshBadges()

    expect(getBriefing).toHaveBeenCalledWith(null)
    expect(listMessages).toHaveBeenCalledWith({ label: 'INBOX', max: 20 })
    expect(store.overdue).toBe(3)
    expect(store.importantMail).toBe(2)
  })

  it('keeps both badges at 0 when the requests fail', async () => {
    vi.mocked(getBriefing).mockRejectedValue(new Error('down'))
    vi.mocked(listMessages).mockRejectedValue(new Error('not connected'))
    const store = useShellStore()

    await store.refreshBadges()

    expect(store.overdue).toBe(0)
    expect(store.importantMail).toBe(0)
  })

  it('keeps the overdue badge when only Gmail fails', async () => {
    vi.mocked(getBriefing).mockResolvedValue(briefing(1))
    vi.mocked(listMessages).mockRejectedValue(new Error('not connected'))
    const store = useShellStore()

    await store.refreshBadges()

    expect(store.overdue).toBe(1)
    expect(store.importantMail).toBe(0)
  })

  it('remembers the collapsed sidebar', () => {
    const store = useShellStore()
    expect(store.collapsed).toBe(false)

    store.toggleCollapsed()
    expect(store.collapsed).toBe(true)
    expect(localStorage.getItem(NAV_COLLAPSED_STORAGE_KEY)).toBe('true')

    setActivePinia(createPinia())
    expect(useShellStore().collapsed).toBe(true)
  })
})
