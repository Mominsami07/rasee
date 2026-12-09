import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { groupMemoryItems, useMemoryStore } from '../memory'
import { ApiError } from '../../services/http'
import {
  createMemoryItem,
  deleteMemoryItem,
  listMemoryItems,
  updateMemoryItem,
  type MemoryItem,
} from '../../services/memoryApi'

vi.mock('../../services/memoryApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../services/memoryApi')>()
  return {
    ...actual,
    listMemoryItems: vi.fn(),
    createMemoryItem: vi.fn(),
    updateMemoryItem: vi.fn(),
    deleteMemoryItem: vi.fn(),
  }
})

function makeItem(overrides: Partial<MemoryItem> = {}): MemoryItem {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    text: 'I prefer deep work before noon',
    category: 'preference',
    source: 'user',
    pinned: false,
    createdAtUtc: '2026-12-08T10:00:00Z',
    updatedAtUtc: '2026-12-08T10:00:00Z',
    ...overrides,
  }
}

describe('useMemoryStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('loads the notes in display order (category, pinned first, newest)', async () => {
    vi.mocked(listMemoryItems).mockResolvedValue([
      makeItem({ id: 'other', category: 'other', createdAtUtc: '2026-12-08T12:00:00Z' }),
      makeItem({ id: 'old', category: 'preference', createdAtUtc: '2026-12-08T09:00:00Z' }),
      makeItem({ id: 'person', category: 'person' }),
      makeItem({ id: 'pinned', category: 'preference', pinned: true, createdAtUtc: '2026-12-08T08:00:00Z' }),
      makeItem({ id: 'new', category: 'preference', createdAtUtc: '2026-12-08T11:00:00Z' }),
    ])
    const store = useMemoryStore()

    await store.load()

    expect(store.items.map((item) => item.id)).toEqual(['pinned', 'new', 'old', 'person', 'other'])
    expect(store.loaded).toBe(true)
    expect(store.count).toBe(5)
  })

  it('keeps an ApiError when the list fails', async () => {
    vi.mocked(listMemoryItems).mockRejectedValue(new ApiError('API down', { status: 500 }))
    const store = useMemoryStore()

    await store.load()

    expect(store.error?.status).toBe(500)
    expect(store.items).toEqual([])
    expect(store.loading).toBe(false)
  })

  it('keeps the newest list when an older answer arrives late', async () => {
    let resolveOlder: (items: MemoryItem[]) => void = () => {}
    vi.mocked(listMemoryItems)
      .mockImplementationOnce(() => new Promise<MemoryItem[]>((resolve) => (resolveOlder = resolve)))
      .mockResolvedValueOnce([makeItem({ id: 'newer' })])

    const store = useMemoryStore()
    const first = store.load()
    await store.load()

    resolveOlder([makeItem({ id: 'older' })])
    await first

    expect(store.items.map((item) => item.id)).toEqual(['newer'])
  })

  it('creates a note and inserts it in its place', async () => {
    vi.mocked(listMemoryItems).mockResolvedValue([makeItem({ id: 'a', category: 'preference' })])
    vi.mocked(createMemoryItem).mockResolvedValue(
      makeItem({ id: 'b', category: 'preference', text: 'Newer note', createdAtUtc: '2026-12-09T10:00:00Z' }),
    )
    const store = useMemoryStore()
    await store.load()

    await store.create({ text: 'Newer note', category: 'preference', pinned: false })

    expect(createMemoryItem).toHaveBeenCalledWith({
      text: 'Newer note',
      category: 'preference',
      pinned: false,
    })
    expect(store.items.map((item) => item.id)).toEqual(['b', 'a'])
  })

  it('keeps a failed create out of the list and its error under the create key', async () => {
    vi.mocked(listMemoryItems).mockResolvedValue([makeItem({ id: 'a' })])
    const duplicate = new ApiError('already saved', {
      status: 409,
      code: 'memory_duplicate',
      errors: { text: ['memory_duplicate: this note is already saved.'] },
    })
    vi.mocked(createMemoryItem).mockRejectedValue(duplicate)
    const store = useMemoryStore()
    await store.load()

    await expect(
      store.create({ text: 'I prefer deep work before noon', category: 'preference', pinned: false }),
    ).rejects.toBe(duplicate)

    expect(store.items.map((item) => item.id)).toEqual(['a'])
    expect(store.errorFor('create')?.code).toBe('memory_duplicate')

    store.clearError('create')
    expect(store.errorFor('create')).toBeNull()
  })

  it('updates a note and moves it when its category changes', async () => {
    vi.mocked(listMemoryItems).mockResolvedValue([
      makeItem({ id: 'a', category: 'preference' }),
      makeItem({ id: 'b', category: 'person' }),
    ])
    vi.mocked(updateMemoryItem).mockResolvedValue(makeItem({ id: 'a', category: 'other', text: 'Moved' }))
    const store = useMemoryStore()
    await store.load()

    await store.update('a', { text: 'Moved', category: 'other', pinned: false })

    expect(updateMemoryItem).toHaveBeenCalledWith('a', {
      text: 'Moved',
      category: 'other',
      pinned: false,
    })
    expect(store.items.map((item) => item.id)).toEqual(['b', 'a'])
    expect(store.items[1].text).toBe('Moved')
  })

  it('pins a note: a full update with its text and category, then pinned first', async () => {
    vi.mocked(listMemoryItems).mockResolvedValue([
      makeItem({ id: 'a', createdAtUtc: '2026-12-08T09:00:00Z' }),
      makeItem({ id: 'b', createdAtUtc: '2026-12-08T10:00:00Z' }),
    ])
    vi.mocked(updateMemoryItem).mockResolvedValue(
      makeItem({ id: 'a', pinned: true, createdAtUtc: '2026-12-08T09:00:00Z' }),
    )
    const store = useMemoryStore()
    await store.load()

    await store.setPinned('a', true)

    expect(updateMemoryItem).toHaveBeenCalledWith('a', {
      text: 'I prefer deep work before noon',
      category: 'preference',
      pinned: true,
    })
    expect(store.items.map((item) => item.id)).toEqual(['a', 'b'])
    expect(store.items[0].pinned).toBe(true)
  })

  it('deletes a note after the API answered', async () => {
    vi.mocked(listMemoryItems).mockResolvedValue([makeItem({ id: 'a' }), makeItem({ id: 'b' })])
    vi.mocked(deleteMemoryItem).mockResolvedValue(undefined)
    const store = useMemoryStore()
    await store.load()

    await store.remove('a')

    expect(deleteMemoryItem).toHaveBeenCalledWith('a')
    expect(store.items.map((item) => item.id)).toEqual(['b'])
  })

  it('keeps the note when the delete fails', async () => {
    vi.mocked(listMemoryItems).mockResolvedValue([makeItem({ id: 'a' })])
    vi.mocked(deleteMemoryItem).mockRejectedValue(new ApiError('Not found.', { status: 404 }))
    const store = useMemoryStore()
    await store.load()

    await expect(store.remove('a')).rejects.toBeInstanceOf(ApiError)

    expect(store.items.map((item) => item.id)).toEqual(['a'])
    expect(store.errorFor('delete:a')?.status).toBe(404)
  })

  it('does not start the same operation twice (double-submit guard)', async () => {
    let resolveCreate: (item: MemoryItem) => void = () => {}
    vi.mocked(createMemoryItem).mockImplementation(
      () => new Promise<MemoryItem>((resolve) => (resolveCreate = resolve)),
    )
    const store = useMemoryStore()
    const input = { text: 'A note', category: 'other' as const, pinned: false }

    const first = store.create(input)
    expect(store.isPending('create')).toBe(true)
    await expect(store.create(input)).rejects.toThrow(/already in flight/)
    expect(createMemoryItem).toHaveBeenCalledTimes(1)

    resolveCreate(makeItem({ id: 'new', category: 'other', text: 'A note' }))
    await first
    expect(store.isPending('create')).toBe(false)
  })
})

describe('groupMemoryItems', () => {
  it('keeps the category order and puts pinned notes first in each group', () => {
    const groups = groupMemoryItems([
      makeItem({ id: 'routine', category: 'routine' }),
      makeItem({ id: 'other', category: 'other' }),
      makeItem({ id: 'pref-old', category: 'preference', createdAtUtc: '2026-12-08T09:00:00Z' }),
      makeItem({ id: 'person', category: 'person' }),
      makeItem({ id: 'pref-pinned', category: 'preference', pinned: true }),
    ])

    expect(groups.map((group) => group.category)).toEqual([
      'preference',
      'person',
      'routine',
      'other',
    ])
    expect(groups[0].items.map((item) => item.id)).toEqual(['pref-pinned', 'pref-old'])
  })
})
