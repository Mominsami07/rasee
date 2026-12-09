/**
 * The diff of an approval card (design-tracking.md 3 R-05, image 6): for a task update, which
 * arguments change the stored task, the old value and the new one.
 *
 * The old values come from GET /api/tasks/{id} (fetched by the card, once). Everything here is
 * pure and never trusts the argument JSON: the arguments and the task fields are data.
 */

import type { AssistantAction } from '../services/assistantApi'
import { actionArguments, formatValue } from './actionView'

/** The tools that change one stored task, so their arguments can be diffed against it. */
const DIFFABLE_TASK_TOOLS = new Set(['update_task', 'set_task_status'])

/** The id of the task a pending task-update action changes, or null (no diff then). */
export function diffableTaskId(action: AssistantAction): string | null {
  if (action.status !== 'pendingApproval' || !DIFFABLE_TASK_TOOLS.has(action.toolName)) {
    return null
  }
  const id = actionArguments(action)?.id
  return typeof id === 'string' && id !== '' ? id : null
}

/** One line of the diff table: the field, the current value (null when unknown) and the new one. */
export interface DiffRow {
  field: string
  oldValue: string | null
  newValue: string
}

/** How a raw field is shown: `categoryId` is the "category" row. */
const FIELD_LABELS: Record<string, string> = { categoryId: 'category' }

/** What a category id is called when the categories store does not know it. */
export const UNKNOWN_CATEGORY = 'a category'

/** Where the diff can read a category's name (the categories store, when it is loaded). */
export interface DiffLookup {
  categoryName?: (id: string) => string | null
}

/** An empty value: null, undefined, "" and whitespace-only text are all "no value". */
function isEmpty(value: string): boolean {
  return value.trim() === ''
}

/**
 * Values are compared loosely: `High` and `high` are the same priority, and an empty value
 * equals another empty one (null, "" and "   " never count as a change).
 */
function sameValue(left: string, right: string): boolean {
  if (isEmpty(left) || isEmpty(right)) {
    return isEmpty(left) && isEmpty(right)
  }
  return left.trim().toLowerCase() === right.trim().toLowerCase()
}

/** A value as one line of text; an empty value is shown as "none" (a cleared field). */
function cell(value: string): string {
  return isEmpty(value) ? 'none' : value
}

/** The shown value of a field: a category is named (or "a category"), anything else as is. */
function displayValue(field: string, value: string, lookup: DiffLookup): string {
  if (field !== 'categoryId' || isEmpty(value)) {
    return cell(value)
  }
  const name = lookup.categoryName?.(value.trim()) ?? ''
  return name.trim() === '' ? UNKNOWN_CATEGORY : name
}

/**
 * The rows of the diff table. With a loaded task only the fields that change are kept; while
 * the task is unknown every given argument is listed with its new value only (oldValue null).
 * The `id` is never a row: it identifies the task, it is not a change. A category is compared
 * by its id and shown by its name.
 */
export function approvalDiffRows(
  action: AssistantAction,
  task: Record<string, unknown> | null,
  lookup: DiffLookup = {},
): DiffRow[] {
  const args = actionArguments(action)
  if (!args) {
    return []
  }

  const rows: DiffRow[] = []
  for (const [field, value] of Object.entries(args)) {
    if (field === 'id') {
      continue
    }
    const rawNew = formatValue(value)
    const rawOld = task === null ? '' : formatValue(task[field])
    if (task !== null && sameValue(rawOld, rawNew)) {
      continue
    }
    rows.push({
      field: FIELD_LABELS[field] ?? field,
      oldValue: task === null ? null : displayValue(field, rawOld, lookup),
      newValue: displayValue(field, rawNew, lookup),
    })
  }
  return rows
}
