import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import MemoryView from '../MemoryView.vue'
import { createAppRouter } from '../../../router'
import { ApiError } from '../../../services/http'
import {
  createMemoryItem,
  deleteMemoryItem,
  listMemoryItems,
  updateMemoryItem,
  type MemoryItem,
} from '../../../services/memoryApi'

vi.mock('../../../services/memoryApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../services/memoryApi')>()
  return {
    ...actual,
    listMemoryItems: vi.fn(),
    createMemoryItem: vi.fn(),
    updateMemoryItem: vi.fn(),
    deleteMemoryItem: vi.fn(),
  }
})

const WARNING =
  'Saved notes are sent to the AI with your chats and daily plans. Do not save passwords or secrets.'

function makeItem(overrides: Partial<MemoryItem> = {}): MemoryItem {
  return {
    id: 'aaaaaaaa-0000-0000-0000-000000000001',
    text: 'I prefer deep work before noon',
    category: 'preference',
    source: 'user',
    pinned: false,
    createdAtUtc: '2026-12-08T10:00:00Z',
    updatedAtUtc: '2026-12-08T10:00:00Z',
    ...overrides,
  }
}

const preferenceOld = makeItem({ id: 'pref-old', createdAtUtc: '2026-12-08T09:00:00Z' })
const preferencePinned = makeItem({
  id: 'pref-pinned',
  text: 'No meetings on Friday afternoons',
  pinned: true,
})
const person = makeItem({
  id: 'person',
  text: 'Dana Lee is my manager',
  category: 'person',
  source: 'assistant',
})
const routine = makeItem({ id: 'routine', text: 'I plan on Monday morning', category: 'routine' })

async function mountView() {
  const router = createAppRouter(createMemoryHistory())
  await router.push('/memory')
  await router.isReady()

  const wrapper = mount(MemoryView, { global: { plugins: [router, createPinia()] } })
  await flushPromises()
  return wrapper
}

describe('MemoryView', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(listMemoryItems).mockResolvedValue([preferenceOld, person, preferencePinned, routine])
  })

  it('shows the exact warning at the top', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="memory-warning"]').text()).toBe(WARNING)
  })

  it('groups by category in order with pinned notes first', async () => {
    const wrapper = await mountView()

    const groups = wrapper.findAll('[data-testid^="memory-group-"]')
    expect(groups.map((group) => group.attributes('data-testid'))).toEqual([
      'memory-group-preference',
      'memory-group-person',
      'memory-group-routine',
    ])

    const preference = wrapper.find('[data-testid="memory-group-preference"]')
    const texts = preference.findAll('[data-testid^="memory-text-"]').map((item) => item.text())
    expect(texts).toEqual(['No meetings on Friday afternoons', 'I prefer deep work before noon'])
  })

  it('shows the source badge of each note', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="memory-source-pref-old"]').text()).toBe('You')
    expect(wrapper.find('[data-testid="memory-source-person"]').text()).toBe('Assistant, approved')
  })

  it('counts the notes against the cap', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="memory-count"]').text()).toBe('4 of 100 notes')
  })

  it('shows the empty state and the zero count', async () => {
    vi.mocked(listMemoryItems).mockResolvedValue([])
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="memory-empty"]').text()).toBe('No saved notes yet.')
    expect(wrapper.find('[data-testid="memory-count"]').text()).toBe('0 of 100 notes')
    expect(wrapper.find('[data-testid="memory-list"]').exists()).toBe(false)
  })

  it('saves a note with the chosen category', async () => {
    vi.mocked(createMemoryItem).mockResolvedValue(
      makeItem({ id: 'new', text: 'I like short meetings', category: 'other' }),
    )
    const wrapper = await mountView()

    await wrapper.find('[data-testid="memory-text"]').setValue('I like short meetings')
    await wrapper.find('[data-testid="memory-category"]').setValue('other')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(createMemoryItem).toHaveBeenCalledWith({
      text: 'I like short meetings',
      category: 'other',
      pinned: false,
    })
    expect(wrapper.find('[data-testid="memory-group-other"]').text()).toContain(
      'I like short meetings',
    )
  })

  it('keeps the text counter', async () => {
    const wrapper = await mountView()

    await wrapper.find('[data-testid="memory-text"]').setValue('abc')

    expect(wrapper.find('[data-testid="memory-text-counter"]').text()).toBe('3 / 300')
    expect(wrapper.find('[data-testid="memory-text"]').attributes('maxlength')).toBe('300')
  })

  it('shows several field errors at once', async () => {
    vi.mocked(createMemoryItem).mockRejectedValue(
      new ApiError('rejected', {
        status: 400,
        errors: {
          text: ['Text is required.'],
          category: ['Unknown memory category. Allowed: preference, person, routine, other.'],
        },
      }),
    )
    const wrapper = await mountView()

    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="memory-text-error"]').text()).toContain('Text is required.')
    expect(wrapper.find('[data-testid="memory-category-error"]').text()).toContain(
      'Unknown memory category.',
    )
  })

  it('says a secret was not saved', async () => {
    vi.mocked(createMemoryItem).mockRejectedValue(
      new ApiError('rejected', {
        status: 400,
        errors: {
          text: ['memory_secret: text must not contain a password, API key or other secret.'],
        },
      }),
    )
    const wrapper = await mountView()

    await wrapper.find('[data-testid="memory-text"]').setValue('key sk-abcdefghijklmnopqrstuvwx')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="memory-text-error"]').text()).toBe(
      'This looks like a password or key. It was not saved.',
    )
  })

  it('says a duplicate note was not saved', async () => {
    vi.mocked(createMemoryItem).mockRejectedValue(
      new ApiError('exists', {
        status: 409,
        code: 'memory_duplicate',
        errors: { text: ['memory_duplicate: this note is already saved.'] },
      }),
    )
    const wrapper = await mountView()

    await wrapper.find('[data-testid="memory-text"]').setValue('I prefer deep work before noon')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="memory-text-error"]').text()).toBe(
      'You already saved this note.',
    )
  })

  it('says the cap is reached', async () => {
    vi.mocked(createMemoryItem).mockRejectedValue(
      new ApiError('limit', {
        status: 409,
        code: 'memory_limit',
        errors: { text: ['memory_limit: at most 100 memory items can be saved. Delete one first.'] },
      }),
    )
    const wrapper = await mountView()

    await wrapper.find('[data-testid="memory-text"]').setValue('One note too many')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="memory-text-error"]').text()).toBe(
      'You have 100 notes, the maximum. Delete one first.',
    )
  })

  it('pins and unpins a note', async () => {
    vi.mocked(updateMemoryItem).mockResolvedValue({ ...preferenceOld, pinned: true })
    const wrapper = await mountView()

    await wrapper.find('[data-testid="memory-pin-pref-old"]').trigger('click')
    await flushPromises()

    expect(updateMemoryItem).toHaveBeenCalledWith('pref-old', {
      text: preferenceOld.text,
      category: 'preference',
      pinned: true,
    })
    expect(wrapper.find('[data-testid="memory-pin-pref-old"]').text()).toBe('Unpin')
  })

  it('edits a note inline and shows its validation errors', async () => {
    vi.mocked(updateMemoryItem).mockRejectedValueOnce(
      new ApiError('rejected', {
        status: 400,
        errors: { text: ['Text must be one line (no line breaks).'] },
      }),
    )
    const wrapper = await mountView()

    await wrapper.find('[data-testid="memory-edit-pref-old"]').trigger('click')
    await wrapper.find('[data-testid="memory-edit-text-pref-old"]').setValue('Two lines')
    await wrapper.find('[data-testid="memory-edit-save-pref-old"]').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="memory-edit-text-error-pref-old"]').text()).toContain(
      'Text must be one line',
    )

    vi.mocked(updateMemoryItem).mockResolvedValueOnce({ ...preferenceOld, text: 'Deep work first' })
    await wrapper.find('[data-testid="memory-edit-text-pref-old"]').setValue('Deep work first')
    await wrapper.find('[data-testid="memory-edit-save-pref-old"]').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="memory-text-pref-old"]').text()).toBe('Deep work first')
    expect(wrapper.find('[data-testid="memory-edit-text-pref-old"]').exists()).toBe(false)
  })

  it('asks before deleting a note and only then calls the API', async () => {
    vi.mocked(deleteMemoryItem).mockResolvedValue(undefined)
    const wrapper = await mountView()

    await wrapper.find('[data-testid="memory-delete-pref-old"]').trigger('click')
    const confirmation = wrapper.find('[data-testid="memory-delete-confirmation-pref-old"]')
    expect(confirmation.text()).toContain('Delete this note?')
    expect(confirmation.text()).toContain('Yes')
    expect(confirmation.text()).toContain('No')
    expect(deleteMemoryItem).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="memory-delete-cancel-pref-old"]').trigger('click')
    expect(deleteMemoryItem).not.toHaveBeenCalled()

    await wrapper.find('[data-testid="memory-delete-pref-old"]').trigger('click')
    await wrapper.find('[data-testid="memory-delete-confirm-pref-old"]').trigger('click')
    await flushPromises()

    expect(deleteMemoryItem).toHaveBeenCalledWith('pref-old')
    expect(wrapper.find('[data-testid="memory-item-pref-old"]').exists()).toBe(false)
  })

  // Mandatory 1: the view renders in each of the three themes (the tokens follow data-theme).
  it.each(['periwinkle', 'warm', 'dark'])('renders in the %s theme', async (theme) => {
    document.documentElement.dataset.theme = theme
    try {
      const wrapper = await mountView()

      expect(document.documentElement.dataset.theme).toBe(theme)
      expect(wrapper.find('[data-testid="memory-view"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="memory-warning"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="memory-group-preference"]').exists()).toBe(true)
    } finally {
      delete document.documentElement.dataset.theme
    }
  })

  // Mandatory 3: a hostile note renders literally.
  it('renders hostile text in a memory entry literally', async () => {
    const hostile = '<img src=x onerror=alert(1)> <script>alert(2)</script>'
    vi.mocked(listMemoryItems).mockResolvedValue([makeItem({ id: 'hostile', text: hostile })])
    const wrapper = await mountView()

    expect(wrapper.find('[data-testid="memory-text-hostile"]').text()).toBe(hostile)
    expect(wrapper.find('img').exists()).toBe(false)
    expect(wrapper.find('script').exists()).toBe(false)
  })
})
