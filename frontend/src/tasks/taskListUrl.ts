/**
 * Mapping between the task list query and the URL query string of `/tasks`.
 *
 * The URL is the single source of truth for the list view: filters, sorting and paging are read
 * from it and written back to it, so reload and back/forward restore exactly the same view.
 * Defaults are left out of the URL to keep it short, and unknown or invalid values are ignored
 * (they would make the API answer 400).
 */

import {
  DEFAULT_PAGE_SIZE,
  DEFAULT_TASK_QUERY,
  TASK_PRIORITIES,
  TASK_SORT_FIELDS,
  TASK_STATUSES,
  type SortDirection,
  type TaskListQuery,
  type TaskPriority,
  type TaskSortBy,
  type TaskStatus,
} from '../services/tasksApi'

/** Raw query values as the router hands them over: a string, null, or an array of those. */
export type RawQuery = Record<string, string | (string | null)[] | null | undefined>

/** The largest page size the API accepts. */
export const MAX_PAGE_SIZE = 100

function firstValue(raw: RawQuery, key: string): string | null {
  const value = raw[key]
  if (Array.isArray(value)) {
    return value.find((entry): entry is string => typeof entry === 'string') ?? null
  }
  return value ?? null
}

/** Comma-separated list parsed against the known values; unknown entries are dropped. */
function parseEnumList<T extends string>(raw: string | null, allowed: readonly T[]): T[] {
  if (!raw) {
    return []
  }

  const parsed: T[] = []
  for (const part of raw.split(',')) {
    const value = allowed.find((candidate) => candidate.toLowerCase() === part.trim().toLowerCase())
    if (value && !parsed.includes(value)) {
      parsed.push(value)
    }
  }
  return parsed
}

function parsePositiveInt(raw: string | null, fallback: number, maximum?: number): number {
  if (!raw) {
    return fallback
  }
  const value = Number(raw)
  if (!Number.isInteger(value) || value < 1 || (maximum !== undefined && value > maximum)) {
    return fallback
  }
  return value
}

function parseSortBy(raw: string | null): TaskSortBy {
  const match = TASK_SORT_FIELDS.find((field) => field.toLowerCase() === raw?.trim().toLowerCase())
  return match ?? DEFAULT_TASK_QUERY.sortBy
}

function parseSortDir(raw: string | null): SortDirection {
  return raw?.trim().toLowerCase() === 'desc' ? 'desc' : 'asc'
}

/** Reads the list query from a URL query string, falling back to the defaults. */
export function queryFromUrl(raw: RawQuery): TaskListQuery {
  const overdue = firstValue(raw, 'overdue')?.trim().toLowerCase()
  return {
    statuses: parseEnumList<TaskStatus>(firstValue(raw, 'status'), TASK_STATUSES),
    priorities: parseEnumList<TaskPriority>(firstValue(raw, 'priority'), TASK_PRIORITIES),
    categoryId: firstValue(raw, 'categoryId')?.trim() || null,
    overdueOnly: overdue === 'true',
    search: firstValue(raw, 'search') ?? '',
    sortBy: parseSortBy(firstValue(raw, 'sortBy')),
    sortDir: parseSortDir(firstValue(raw, 'sortDir')),
    page: parsePositiveInt(firstValue(raw, 'page'), 1),
    pageSize: parsePositiveInt(firstValue(raw, 'pageSize'), DEFAULT_PAGE_SIZE, MAX_PAGE_SIZE),
  }
}

/** Writes the list query to a URL query object, omitting default values. */
export function urlFromQuery(query: TaskListQuery): Record<string, string> {
  const url: Record<string, string> = {}
  if (query.statuses.length > 0) url.status = query.statuses.join(',')
  if (query.priorities.length > 0) url.priority = query.priorities.join(',')
  if (query.categoryId) url.categoryId = query.categoryId
  if (query.overdueOnly) url.overdue = 'true'
  if (query.search.trim()) url.search = query.search.trim()
  if (query.sortBy !== DEFAULT_TASK_QUERY.sortBy) url.sortBy = query.sortBy
  if (query.sortDir !== DEFAULT_TASK_QUERY.sortDir) url.sortDir = query.sortDir
  if (query.page !== 1) url.page = String(query.page)
  if (query.pageSize !== DEFAULT_PAGE_SIZE) url.pageSize = String(query.pageSize)
  return url
}

/** True when the query differs from the defaults (used to pick the empty-state message). */
export function hasActiveFilters(query: TaskListQuery): boolean {
  return (
    query.statuses.length > 0 ||
    query.priorities.length > 0 ||
    query.categoryId !== null ||
    query.overdueOnly ||
    query.search.trim() !== ''
  )
}

/** Total number of pages for a result count (at least 1). */
export function pageCount(totalCount: number, pageSize: number): number {
  return Math.max(1, Math.ceil(totalCount / Math.max(1, pageSize)))
}
