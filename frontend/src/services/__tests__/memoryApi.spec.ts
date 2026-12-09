import { describe, expect, it, vi } from 'vitest'
import { ApiError } from '../http'
import {
  createMemoryItem,
  deleteMemoryItem,
  fieldMessages,
  isMemoryDuplicate,
  isMemoryLimit,
  isMemoryNotFound,
  listMemoryItems,
  memoryErrorMessage,
  memoryFieldErrors,
  updateMemoryItem,
  type MemoryItem,
} from '../memoryApi'

function jsonResponse(status: number, body: unknown): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as unknown as Response
}

const item: MemoryItem = {
  id: '11111111-1111-1111-1111-111111111111',
  text: 'I prefer deep work before noon',
  category: 'preference',
  source: 'user',
  pinned: false,
  createdAtUtc: '2026-12-08T10:00:00Z',
  updatedAtUtc: '2026-12-08T10:00:00Z',
}

const input = { text: item.text, category: 'preference' as const, pinned: false }

describe('memoryApi', () => {
  it('lists every note at /api/memory without a query', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, [item]))

    await expect(listMemoryItems(undefined, { fetchImpl: fetchMock })).resolves.toEqual([item])

    expect(fetchMock.mock.calls[0][0]).toBe('/api/memory')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('GET')
  })

  it('encodes the category filter in the query string', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, [item]))

    await listMemoryItems('preference', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/memory?category=preference')
  })

  it('leaves the category out when it is null', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, []))

    await listMemoryItems(null, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/memory')
  })

  it('creates with POST and the JSON body', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, item))

    await expect(createMemoryItem(input, { fetchImpl: fetchMock })).resolves.toEqual(item)

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/memory')
    expect(init.method).toBe('POST')
    expect((init.headers as Record<string, string>)['Content-Type']).toBe('application/json')
    expect(JSON.parse(String(init.body))).toEqual(input)
  })

  it('updates with PUT on the item path', async () => {
    const pinned = { ...item, pinned: true }
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, pinned))

    await expect(
      updateMemoryItem(item.id, { ...input, pinned: true }, { fetchImpl: fetchMock }),
    ).resolves.toEqual(pinned)

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe(`/api/memory/${item.id}`)
    expect(init.method).toBe('PUT')
    expect(JSON.parse(String(init.body))).toEqual({ ...input, pinned: true })
  })

  it('deletes with DELETE and accepts the empty 204 answer', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 204,
      json: async () => {
        throw new SyntaxError('No content')
      },
    } as unknown as Response)

    await expect(deleteMemoryItem(item.id, { fetchImpl: fetchMock })).resolves.toBeUndefined()
    expect(fetchMock.mock.calls[0][0]).toBe(`/api/memory/${item.id}`)
    expect(fetchMock.mock.calls[0][1]?.method).toBe('DELETE')
  })

  it('keeps every field error of a 400', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: {
          text: ['Text is required.'],
          category: ['Category is required. Allowed: preference, person, routine, other.'],
        },
      }),
    )

    const error = (await createMemoryItem(input, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.isValidation).toBe(true)
    expect(error.errors.text).toEqual(['Text is required.'])
    expect(error.errors.category).toEqual([
      'Category is required. Allowed: preference, person, routine, other.',
    ])
    expect(memoryFieldErrors(error)).toEqual(error.errors)
  })

  it('types a 409 memory_duplicate by its code', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'The memory item already exists.',
        status: 409,
        type: 'https://personal-executive.local/problems/memory_duplicate',
        code: 'memory_duplicate',
        errors: { text: ['memory_duplicate: this note is already saved.'] },
      }),
    )

    const error = (await createMemoryItem(input, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(409)
    expect(error.code).toBe('memory_duplicate')
    expect(isMemoryDuplicate(error)).toBe(true)
    expect(isMemoryLimit(error)).toBe(false)
    expect(memoryErrorMessage(error)).toBe('You already saved this note.')
  })

  it('types a 409 memory_limit by its code', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'The memory limit is reached.',
        status: 409,
        type: 'https://personal-executive.local/problems/memory_limit',
        code: 'memory_limit',
        errors: { text: ['memory_limit: at most 100 memory items can be saved. Delete one first.'] },
      }),
    )

    const error = (await createMemoryItem(input, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(isMemoryLimit(error)).toBe(true)
    expect(isMemoryDuplicate(error)).toBe(false)
    expect(memoryErrorMessage(error)).toBe('You have 100 notes, the maximum. Delete one first.')
  })

  it('still recognises the code from the type URI alone', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        status: 409,
        type: 'https://personal-executive.local/problems/memory_limit',
      }),
    )

    const error = (await createMemoryItem(input, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.code).toBeNull()
    expect(isMemoryLimit(error)).toBe(true)
  })

  it('types a 404 of an unknown or deleted note', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(404, {
        title: 'Memory item not found.',
        status: 404,
        detail: `No memory item with id '${item.id}' exists.`,
      }),
    )

    const error = (await updateMemoryItem(item.id, input, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(404)
    expect(isMemoryNotFound(error)).toBe(true)
    expect(isMemoryDuplicate(error)).toBe(false)
    expect(memoryErrorMessage(error)).toContain('no longer exists')
  })

  it('names a secret field error in plain words', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        status: 400,
        errors: { text: ['memory_secret: text must not contain a password, API key or other secret.'] },
      }),
    )

    const error = (await createMemoryItem(input, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(memoryErrorMessage(error)).toBe('This looks like a password or key. It was not saved.')
  })

  it('drops the known code prefixes from field messages but keeps other text', () => {
    expect(
      fieldMessages([
        'memory_secret: text must not contain a password, API key or other secret.',
        'Text is required.',
      ]),
    ).toEqual(['text must not contain a password, API key or other secret.', 'Text is required.'])
    expect(fieldMessages(undefined)).toEqual([])
  })
})
