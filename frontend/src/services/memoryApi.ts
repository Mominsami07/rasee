/**
 * Typed client for the Memory API (`backend/src/PersonalExecutive.Api/Modules/Memory/MemoryEndpoints.cs`,
 * D-015).
 *
 * JSON is camelCase and enums are camelCase strings (`preference`, `assistant`). The endpoints:
 * - `GET /api/memory?category=` lists the notes (pinned first, then newest);
 * - `POST /api/memory` saves one (the source is decided by the server);
 * - `PUT /api/memory/{id}` changes text, category or pin;
 * - `DELETE /api/memory/{id}` deletes one for good.
 *
 * Failures are the shared `ApiError` of `http.ts`: a 400 keeps every field error, a 409 carries
 * the stable code (`memory_duplicate`, `memory_limit`) in `code` and `type`, and a 404 is typed by
 * its status. Every function throws on failure.
 */

import { ApiError, requestJson, type ApiRequestOptions } from './http'

export type MemoryCategory = 'preference' | 'person' | 'routine' | 'other'

export type MemorySource = 'user' | 'assistant'

export const MEMORY_CATEGORIES: readonly MemoryCategory[] = [
  'preference',
  'person',
  'routine',
  'other',
]

/** The labels of the categories, in their logical (not alphabetical) order. */
export const MEMORY_CATEGORY_LABELS: Record<MemoryCategory, string> = {
  preference: 'Preference',
  person: 'Person',
  routine: 'Routine',
  other: 'Other',
}

export const MEMORY_SOURCE_LABELS: Record<MemorySource, string> = {
  user: 'You',
  assistant: 'Assistant, approved',
}

/** The backend limits (`MemoryItem`): 3..300 characters, at most 100 items. */
export const MEMORY_TEXT_MAX_LENGTH = 300

export const MEMORY_TEXT_MIN_LENGTH = 3

export const MEMORY_MAX_ITEMS = 100

/** The stable problem codes of a 409 (`MemoryProblemCodes`). */
export const MEMORY_LIMIT = 'memory_limit'

export const MEMORY_DUPLICATE = 'memory_duplicate'

/** The 400 code of a text that looks like a secret (a field error under `text`). */
export const MEMORY_SECRET = 'memory_secret'

/** One saved note as the API returns it. */
export interface MemoryItem {
  id: string
  text: string
  category: MemoryCategory
  source: MemorySource
  pinned: boolean
  createdAtUtc: string
  updatedAtUtc: string
}

/** Body of a create or update: the editable fields (the source is never sent). */
export interface MemoryInput {
  text: string
  category: MemoryCategory
  pinned: boolean
}

export type MemoryApiOptions = Pick<ApiRequestOptions, 'fetchImpl' | 'signal'>

export async function listMemoryItems(
  category?: MemoryCategory | null,
  options: MemoryApiOptions = {},
): Promise<MemoryItem[]> {
  return requestJson<MemoryItem[]>('/memory', {
    query: category ? { category } : undefined,
    ...options,
  })
}

export async function createMemoryItem(
  input: MemoryInput,
  options: MemoryApiOptions = {},
): Promise<MemoryItem> {
  return requestJson<MemoryItem>('/memory', { method: 'POST', body: input, ...options })
}

export async function updateMemoryItem(
  id: string,
  input: MemoryInput,
  options: MemoryApiOptions = {},
): Promise<MemoryItem> {
  return requestJson<MemoryItem>(`/memory/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: input,
    ...options,
  })
}

export async function deleteMemoryItem(id: string, options: MemoryApiOptions = {}): Promise<void> {
  await requestJson<void>(`/memory/${encodeURIComponent(id)}`, { method: 'DELETE', ...options })
}

/** True for the 409 of a full memory (the code, or its type URI as a fallback). */
export function isMemoryLimit(error: unknown): error is ApiError {
  return isMemoryCode(error, MEMORY_LIMIT)
}

/** True for the 409 of a note that already exists (case-insensitive, trimmed). */
export function isMemoryDuplicate(error: unknown): error is ApiError {
  return isMemoryCode(error, MEMORY_DUPLICATE)
}

/** True for the 404 of a note that no longer exists. */
export function isMemoryNotFound(error: unknown): error is ApiError {
  return error instanceof ApiError && error.isNotFound
}

function isMemoryCode(error: unknown, code: string): error is ApiError {
  if (!(error instanceof ApiError) || error.status !== 409) {
    return false
  }
  // The code is the `code` extension and the last segment of `type`.
  return error.code === code || (error.type ?? '').endsWith(`/${code}`)
}

/**
 * The field errors of a memory failure, keyed by field. A 400 keeps the server's `errors`;
 * a 409 repeats them in the problem body, so its `errors` are used too. Empty for other failures.
 */
export function memoryFieldErrors(error: unknown): Record<string, string[]> {
  if (!(error instanceof ApiError)) {
    return {}
  }
  return error.status === 400 || error.status === 409 ? error.errors : {}
}

/**
 * The one-line message of a memory failure, ready for the page:
 * - a secret (`memory_secret`): "This looks like a password or key. It was not saved.";
 * - a duplicate (409 `memory_duplicate`): "You already saved this note.";
 * - the cap (409 `memory_limit`): "You have 100 notes, the maximum. Delete one first.";
 * - otherwise the problem details message (or the field errors joined when it has none).
 */
export function memoryErrorMessage(error: unknown): string {
  if (isMemoryLimit(error)) {
    return `You have ${MEMORY_MAX_ITEMS} notes, the maximum. Delete one first.`
  }
  if (isMemoryDuplicate(error)) {
    return 'You already saved this note.'
  }

  const fieldErrors = memoryFieldErrors(error)
  const messages = Object.values(fieldErrors).flat()
  if (messages.some((message) => message.startsWith(MEMORY_SECRET))) {
    return 'This looks like a password or key. It was not saved.'
  }

  if (error instanceof ApiError) {
    if (error.status === 404) {
      return 'This note no longer exists. It may have been deleted.'
    }
    if (error.message && error.message !== 'The request was rejected.') {
      return error.message
    }
  }

  return messages.length > 0 ? messages.join(' ') : 'The note could not be saved.'
}

/**
 * The messages of a field, as short display text: the stable code in front of a message
 * (`memory_secret: text must not contain...`) is dropped, because the page says it in plain words.
 */
export function fieldMessages(messages: readonly string[] | undefined): string[] {
  if (!messages) {
    return []
  }
  return messages.map((message) => {
    const separator = message.indexOf(': ')
    const head = separator > 0 ? message.slice(0, separator) : ''
    const known = [MEMORY_SECRET, MEMORY_LIMIT, MEMORY_DUPLICATE]
    return known.includes(head) ? message.slice(separator + 2) : message
  })
}
