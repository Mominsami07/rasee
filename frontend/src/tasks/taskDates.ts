/** Date helpers for the task views. Due dates are date-only strings (`yyyy-MM-dd`). */

import type { Task } from '../services/tasksApi'

export type DueDateBadge = 'overdue' | 'today' | null

/** Parses `yyyy-MM-dd` as a local date (never UTC, so the day cannot shift). */
export function parseIsoDateLocal(value: string | null): Date | null {
  if (!value) {
    return null
  }
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value)
  if (!match) {
    return null
  }
  const date = new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]))
  return Number.isNaN(date.getTime()) ? null : date
}

/** Human readable due date ("Dec 8, 2026"), or the raw value when it is not a date. */
export function formatDueDate(value: string | null, locale?: string): string | null {
  if (!value) {
    return null
  }
  const date = parseIsoDateLocal(value)
  if (!date) {
    return value
  }
  return new Intl.DateTimeFormat(locale, {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
  }).format(date)
}

/**
 * The due date badge: "Overdue" uses the API's `isOverdue` (it knows `App:TimeZone`), "Today"
 * compares the date with today's local date in the browser.
 */
export function dueDateBadge(task: Task, todayIso: string): DueDateBadge {
  if (task.isOverdue) {
    return 'overdue'
  }
  if (task.dueDate && task.dueDate === todayIso) {
    return 'today'
  }
  return null
}
