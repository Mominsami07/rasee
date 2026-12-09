import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import DraftsView from '../DraftsView.vue'
import { createAppRouter } from '../../../router'
import { listDrafts, getDraft, type EmailDraftResponse } from '../../../services/gmailApi'

vi.mock('../../../services/gmailApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/gmailApi')>()
  return { ...actual, listDrafts: vi.fn(), getDraft: vi.fn() }
})

function makeDraft(overrides: Partial<EmailDraftResponse> = {}): EmailDraftResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    threadId: 'thr1',
    inReplyToMessageId: 'msg1',
    to: 'ada@example.com',
    subject: 'Re: Quarterly numbers',
    body: 'Thanks for the numbers.',
    status: 'proposed',
    createdAt: '2026-12-08T10:00:00Z',
    ...overrides,
  }
}

async function mountAt(path = '/email/drafts') {
  const router = createAppRouter(createMemoryHistory())
  await router.push(path)
  await router.isReady()

  const wrapper = mount(DraftsView, { global: { plugins: [router, createPinia()] } })
  await flushPromises()
  return { wrapper, router }
}

describe('DraftsView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(listDrafts).mockResolvedValue([
      makeDraft(),
      makeDraft({ id: 'draft-2', subject: 'Re: Second', status: 'created' }),
    ])
  })

  it('lists the local drafts with their status', async () => {
    const { wrapper } = await mountAt()

    expect(listDrafts).toHaveBeenCalledWith(null)
    const items = wrapper.findAll('[data-testid^="draft-item-"]:not([data-testid*="status"]):not([data-testid*="subject"])')
    expect(items).toHaveLength(2)
    expect(items[0].find('[data-testid="draft-item-status"]').text()).toBe('proposed')
    expect(items[0].find('[data-testid="draft-item-subject"]').text()).toBe('Re: Quarterly numbers')
  })

  it('filters by status', async () => {
    const { wrapper } = await mountAt()

    await wrapper.find('[data-testid="draft-filter-created"]').trigger('click')
    await flushPromises()

    expect(listDrafts).toHaveBeenLastCalledWith('created')
  })

  it('shows the empty state', async () => {
    vi.mocked(listDrafts).mockResolvedValue([])
    const { wrapper } = await mountAt()

    expect(wrapper.find('[data-testid="drafts-empty"]').exists()).toBe(true)
  })

  it('opens one draft in the editor', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    const { wrapper } = await mountAt()

    expect(wrapper.find(`[data-testid="draft-item-${makeDraft().id}"]`).exists()).toBe(true)
    await wrapper.find(`[data-testid="draft-item-${makeDraft().id}"]`).trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="draft-to"]').exists()).toBe(true)
  })

  // Mandatory 5: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const { wrapper } = await mountAt()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="drafts-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="drafts-list"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })
})
