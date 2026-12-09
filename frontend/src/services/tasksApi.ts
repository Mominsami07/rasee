/**
 * Typed client for the Tasks API (`backend/src/PersonalExecutive.Api/Modules/Tasks/TaskEndpoints.cs`).
 *
 * JSON is camelCase and enums are camelCase strings on the wire (`inProgress`, `urgent`); the
 * request DTOs of the backend accept any case for enums, so the helpers send the canonical
 * camelCase value. Every function throws `ApiError` on failure (see `http.ts`).
 */

import { requestJson, type ApiRequestOptions } from './http'

export type TaskStatus = 'todo' | 'inProgress' | 'done' | 'cancelled'

export type TaskPriority = 'low' | 'medium' | 'high' | 'urgent'

export type TaskSortBy = 'dueDate' | 'priority' | 'status' | 'createdAt' | 'updatedAt' | 'title'

export type SortDirection = 'asc' | 'desc'

export const TASK_STATUSES: readonly TaskStatus[] = ['todo', 'inProgress', 'done', 'cancelled']

export const TASK_PRIORITIES: readonly TaskPriority[] = ['low', 'medium', 'high', 'urgent']

export const TASK_SORT_FIELDS: readonly TaskSortBy[] = [
  'dueDate',
  'priority',
  'status',
  'createdAt',
  'updatedAt',
  'title',
]

export const TASK_STATUS_LABELS: Record<TaskStatus, string> = {
  todo: 'To do',
  inProgress: 'In progress',
  done: 'Done',
  cancelled: 'Cancelled',
}

export const TASK_PRIORITY_LABELS: Record<TaskPriority, string> = {
  low: 'Low',
  medium: 'Medium',
  high: 'High',
  urgent: 'Urgent',
}

/** A task as returned by the API; `dueDate` is `yyyy-MM-dd` or null. */
export interface Task {
  id: string
  title: string
  description: string | null
  status: TaskStatus
  priority: TaskPriority
  dueDate: string | null
  categoryId: string | null
  categoryName: string | null
  createdAtUtc: string
  updatedAtUtc: string
  completedAtUtc: string | null
  isOverdue: boolean
}

export interface TaskPage {
  items: Task[]
  page: number
  pageSize: number
  totalCount: number
}

/** Filters, sorting and paging of `GET /api/tasks`; empty values are not sent. */
export interface TaskListQuery {
  statuses: TaskStatus[]
  priorities: TaskPriority[]
  categoryId: string | null
  overdueOnly: boolean
  search: string
  sortBy: TaskSortBy
  sortDir: SortDirection
  page: number
  pageSize: number
}

export const DEFAULT_PAGE_SIZE = 20

export const DEFAULT_TASK_QUERY: TaskListQuery = {
  statuses: [],
  priorities: [],
  categoryId: null,
  overdueOnly: false,
  search: '',
  sortBy: 'dueDate',
  sortDir: 'asc',
  page: 1,
  pageSize: DEFAULT_PAGE_SIZE,
}

/** Editable fields of a task; the same shape for create and update. */
export interface TaskInput {
  title: string
  description: string | null
  status: TaskStatus
  priority: TaskPriority
  dueDate: string | null
  categoryId: string | null
}

/** The query string of `GET /api/tasks`; comma-separated lists, empty values left out. */
export function toQueryParams(query: TaskListQuery): Record<string, string | number | boolean> {
  const params: Record<string, string | number | boolean> = {}
  if (query.statuses.length > 0) params.status = query.statuses.join(',')
  if (query.priorities.length > 0) params.priority = query.priorities.join(',')
  if (query.categoryId) params.categoryId = query.categoryId
  if (query.overdueOnly) params.overdue = true
  if (query.search.trim()) params.search = query.search.trim()
  params.sortBy = query.sortBy
  params.sortDir = query.sortDir
  params.page = query.page
  params.pageSize = query.pageSize
  return params
}

export type TasksApiOptions = Pick<ApiRequestOptions, 'fetchImpl' | 'signal'>

export async function listTasks(
  query: TaskListQuery = DEFAULT_TASK_QUERY,
  options: TasksApiOptions = {},
): Promise<TaskPage> {
  return requestJson<TaskPage>('/tasks', { query: toQueryParams(query), ...options })
}

export async function getTask(id: string, options: TasksApiOptions = {}): Promise<Task> {
  return requestJson<Task>(`/tasks/${encodeURIComponent(id)}`, options)
}

export async function createTask(input: TaskInput, options: TasksApiOptions = {}): Promise<Task> {
  return requestJson<Task>('/tasks', { method: 'POST', body: input, ...options })
}

export async function updateTask(
  id: string,
  input: TaskInput,
  options: TasksApiOptions = {},
): Promise<Task> {
  return requestJson<Task>(`/tasks/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: input,
    ...options,
  })
}

export async function changeTaskStatus(
  id: string,
  status: TaskStatus,
  options: TasksApiOptions = {},
): Promise<Task> {
  return requestJson<Task>(`/tasks/${encodeURIComponent(id)}/status`, {
    method: 'PATCH',
    body: { status },
    ...options,
  })
}

export async function deleteTask(id: string, options: TasksApiOptions = {}): Promise<void> {
  await requestJson<void>(`/tasks/${encodeURIComponent(id)}`, { method: 'DELETE', ...options })
}

/** Today's date as `yyyy-MM-dd` in the browser's local time zone (not UTC). */
export function todayLocalIsoDate(now: Date = new Date()): string {
  const year = now.getFullYear()
  const month = String(now.getMonth() + 1).padStart(2, '0')
  const day = String(now.getDate()).padStart(2, '0')
  return `${year}-${month}-${day}`
}
