import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia, setActivePinia } from 'pinia'
import DraftEditor from '../DraftEditor.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  approveDraft,
  getDraft,
  rejectDraft,
  updateDraft,
  type EmailDraftResponse,
} from '../../../services/gmailApi'
import { useEmailStore } from '../../../stores/email'

vi.mock('../../../services/gmailApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/gmailApi')>()
  return {
    ...actual,
    getDraft: vi.fn(),
    updateDraft: vi.fn(),
    approveDraft: vi.fn(),
    rejectDraft: vi.fn(),
  }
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

async function mountEditor() {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/email/drafts')
  await router.isReady()

  const pinia = createPinia()
  setActivePinia(pinia)
  const store = useEmailStore(pinia)
  const wrapper = mount(DraftEditor, { global: { plugins: [router, pinia] } })
  await flushPromises()
  return { wrapper, store }
}

describe('DraftEditor', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('shows no draft when none is open', async () => {
    const { wrapper } = await mountEditor()
    expect(wrapper.text()).toContain('No draft is open.')
  })

  it('shows the draft fields and every field error of a 400 at once', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(updateDraft).mockRejectedValue(
      new ApiError('validation', {
        status: 400,
        errors: {
          to: ['Recipient must be one valid email address.'],
          subject: ['Subject is required.'],
          body: ['Body is required.'],
        },
      }),
    )
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    await wrapper.find('[data-testid="draft-to"]').setValue('bad')
    await wrapper.find('[data-testid="draft-save"]').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="draft-error-to"]').text()).toContain('valid email address')
    expect(wrapper.find('[data-testid="draft-error-subject"]').text()).toBe('Subject is required.')
    expect(wrapper.find('[data-testid="draft-error-body"]').text()).toBe('Body is required.')
  })

  it('states the exact confirmation sentence and approves only after the confirm', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(approveDraft).mockResolvedValue({
      id: makeDraft().id,
      status: 'created',
      gmailDraftId: 'gmail-draft-1',
      errorCode: null,
      message: 'Draft saved in Gmail. It was not sent.',
    })
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    await wrapper.find('[data-testid="draft-approve-open"]').trigger('click')

    expect(wrapper.find('[data-testid="approve-confirmation-text"]').text()).toBe(
      'This saves the reply as a draft in your Gmail. It will not be sent.',
    )
    expect(approveDraft).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="approve-cancel"]').trigger('click')
    expect(wrapper.find('[data-testid="approve-confirmation"]').exists()).toBe(false)
    expect(approveDraft).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="draft-approve-open"]').trigger('click')
    await wrapper.find('[data-testid="approve-confirm"]').trigger('click')
    await flushPromises()

    expect(approveDraft).toHaveBeenCalledWith(makeDraft().id)
    expect(wrapper.find('[data-testid="draft-decision-message"]').text()).toBe(
      'Draft saved in Gmail. It was not sent.',
    )
    expect(wrapper.find('[data-testid="draft-gmail-id"]').text()).toContain('gmail-draft-1')
  })

  it('shows a failed approve honestly: the message, the code and Not created', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(approveDraft).mockResolvedValue({
      id: makeDraft().id,
      status: 'failed',
      gmailDraftId: null,
      errorCode: 'gmail_500',
      message: 'The draft was not created in Gmail.',
    })
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    await wrapper.find('[data-testid="draft-approve-open"]').trigger('click')
    await wrapper.find('[data-testid="approve-confirm"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="draft-decision-message"]').text()).toBe(
      'The draft was not created in Gmail.',
    )
    expect(wrapper.find('[data-testid="draft-not-created"]').text()).toContain('Not created')
    expect(wrapper.find('[data-testid="draft-not-created"]').text()).toContain('gmail_500')
    expect(wrapper.find('[data-testid="draft-gmail-id"]').exists()).toBe(false)
  })

  it('shows a 409 approve as an error, not as a created draft', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(approveDraft).mockRejectedValue(
      new ApiError('Draft is not proposed.', { status: 409, detail: 'Already decided.' }),
    )
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    await wrapper.find('[data-testid="draft-approve-open"]').trigger('click')
    await wrapper.find('[data-testid="approve-confirm"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="draft-decision"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="draft-decision-error"]').text()).toContain('Draft is not proposed.')
    expect(wrapper.find('[data-testid="draft-status"]').text()).toContain('proposed')
  })

  it('is read-only when the draft is not proposed', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft({ status: 'created' }))
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    expect(wrapper.find('[data-testid="draft-status"]').text()).toContain('read-only')
    expect(wrapper.find('[data-testid="draft-to"]').attributes('readonly')).toBeDefined()
    expect(wrapper.find('[data-testid="draft-subject"]').attributes('readonly')).toBeDefined()
    expect(wrapper.find('[data-testid="draft-body"]').attributes('readonly')).toBeDefined()
    expect(wrapper.find('[data-testid="draft-save"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="draft-approve-open"]').exists()).toBe(false)
  })

  it('rejects a proposed draft', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(rejectDraft).mockResolvedValue({
      id: makeDraft().id,
      status: 'rejected',
      gmailDraftId: null,
      errorCode: null,
      message: 'The draft was rejected. Nothing was created in Gmail.',
    })
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    await wrapper.find('[data-testid="draft-reject"]').trigger('click')
    await flushPromises()

    expect(rejectDraft).toHaveBeenCalledWith(makeDraft().id)
    expect(wrapper.find('[data-testid="draft-status"]').text()).toContain('rejected')
  })

  it('disables approval with a note while the body is edited, and never approves', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    await wrapper.find('[data-testid="draft-body"]').setValue('Edited but not saved.')

    expect(wrapper.find('[data-testid="draft-approve-open"]').attributes('disabled')).toBeDefined()
    expect(wrapper.find('[data-testid="draft-dirty-note"]').text()).toBe('Save your changes first.')

    await wrapper.find('[data-testid="draft-approve-open"]').trigger('click')
    expect(wrapper.find('[data-testid="approve-confirmation"]').exists()).toBe(false)
    expect(approveDraft).not.toHaveBeenCalled()
  })

  it('closes the confirm step when a field is edited', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    await wrapper.find('[data-testid="draft-approve-open"]').trigger('click')
    expect(wrapper.find('[data-testid="approve-confirmation"]').exists()).toBe(true)

    await wrapper.find('[data-testid="draft-subject"]').setValue('Re: changed')

    expect(wrapper.find('[data-testid="approve-confirmation"]').exists()).toBe(false)
    expect(approveDraft).not.toHaveBeenCalled()
  })

  it('enables approval again after Save and confirms the saved To and Subject', async () => {
    const saved = makeDraft({ to: 'grace@example.com', subject: 'Re: saved subject' })
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    vi.mocked(updateDraft).mockResolvedValue(saved)
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    await wrapper.find('[data-testid="draft-to"]').setValue(saved.to)
    await wrapper.find('[data-testid="draft-subject"]').setValue(saved.subject)
    expect(wrapper.find('[data-testid="draft-approve-open"]').attributes('disabled')).toBeDefined()

    await wrapper.find('[data-testid="draft-save"]').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="draft-dirty-note"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="draft-approve-open"]').attributes('disabled')).toBeUndefined()

    await wrapper.find('[data-testid="draft-approve-open"]').trigger('click')

    expect(wrapper.find('[data-testid="approve-confirmation-to"]').text()).toBe('grace@example.com')
    expect(wrapper.find('[data-testid="approve-confirmation-subject"]').text()).toBe(
      'Re: saved subject',
    )
    expect(wrapper.find('[data-testid="approve-confirmation-text"]').text()).toBe(
      'This saves the reply as a draft in your Gmail. It will not be sent.',
    )
  })

  it('never offers a send action', async () => {
    vi.mocked(getDraft).mockResolvedValue(makeDraft())
    const { wrapper, store } = await mountEditor()
    await store.openDraft(makeDraft().id)
    await flushPromises()

    const buttonTexts = wrapper.findAll('button').map((button) => button.text())
    expect(buttonTexts.some((text) => /send/i.test(text))).toBe(false)
    // The only mention of sending is the promise that it does not happen.
    await wrapper.find('[data-testid="draft-approve-open"]').trigger('click')
    expect(wrapper.find('[data-testid="approve-confirmation-text"]').text()).toContain('will not be sent')
  })
})
