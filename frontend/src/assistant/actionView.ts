/**
 * Pure helpers of the assistant chat UI (no Vue): which messages become chat bubbles, where the
 * action cards belong, and how an action is summarised in one line.
 *
 * Action cards are built from the recorded actions only, never from the assistant's text (D-008).
 */

import type {
  AssistantAction,
  AssistantActionStatus,
  MessageResponse,
} from '../services/assistantApi'

/**
 * True for a message that is a chat bubble: user and assistant messages with text. Tool messages
 * and assistant messages that only carry tool calls are hidden (their data is the action cards).
 */
export function isChatBubble(message: MessageResponse): boolean {
  if (message.role === 'tool') {
    return false
  }
  if (message.role === 'assistant' && (message.content ?? '').trim() === '') {
    // A tool-call-only assistant message has no text to show.
    return false
  }
  return (message.content ?? '').trim() !== ''
}

/** The messages of a conversation that are shown as bubbles, in order. */
export function chatMessages(messages: readonly MessageResponse[]): MessageResponse[] {
  return messages.filter(isChatBubble)
}

/** Actions in display order: the oldest first, so each card sits after the messages before it. */
export function actionsOldestFirst(actions: readonly AssistantAction[]): AssistantAction[] {
  return [...actions].sort((left, right) => {
    const byDate = left.createdAtUtc.localeCompare(right.createdAtUtc)
    return byDate !== 0 ? byDate : left.id.localeCompare(right.id)
  })
}

/**
 * Groups the messages and actions of a conversation into one timeline in stored order.
 *
 * An action belongs to the assistant message that requested its tool call (`messageId`). Items
 * are ordered by the message they follow: the cards of one assistant message come right after its
 * bubble (or in its place when it had no text), before the next message.
 */
export type TimelineItem =
  | { kind: 'message'; key: string; message: MessageResponse }
  | { kind: 'action'; key: string; action: AssistantAction }

export function buildTimeline(
  messages: readonly MessageResponse[],
  actions: readonly AssistantAction[],
): TimelineItem[] {
  const ordered = [...messages].sort((left, right) => left.sequence - right.sequence)
  const positionOfMessage = new Map<string, number>()
  ordered.forEach((message, index) => positionOfMessage.set(message.id, index))

  const actionsByMessage = new Map<string, AssistantAction[]>()
  for (const action of actionsOldestFirst(actions)) {
    const list = actionsByMessage.get(action.messageId) ?? []
    list.push(action)
    actionsByMessage.set(action.messageId, list)
  }

  const items: TimelineItem[] = []
  const emitted = new Set<string>()

  const emitActions = (messageId: string) => {
    if (emitted.has(messageId)) {
      return
    }
    emitted.add(messageId)
    for (const action of actionsByMessage.get(messageId) ?? []) {
      items.push({ kind: 'action', key: `action-${action.id}`, action })
    }
  }

  for (const message of ordered) {
    if (isChatBubble(message)) {
      items.push({ kind: 'message', key: `message-${message.id}`, message })
    }
    if (message.role === 'assistant') {
      emitActions(message.id)
    }
  }

  // An action whose message is not in the list (should not happen) is still shown, at the end.
  for (const [messageId, list] of actionsByMessage) {
    if (!positionOfMessage.has(messageId) && !emitted.has(messageId)) {
      emitted.add(messageId)
      for (const action of list) {
        items.push({ kind: 'action', key: `action-${action.id}`, action })
      }
    }
  }

  return items
}

/** The arguments of an action as a plain object (or null when they are not an object). */
export function actionArguments(action: AssistantAction): Record<string, unknown> | null {
  const value = action.arguments
  return value !== null && typeof value === 'object' && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null
}

/** One value as short readable text ("Write the report", "2", "todo, done"). */
export function formatValue(value: unknown): string {
  if (value === null || value === undefined) {
    return ''
  }
  if (typeof value === 'string') {
    return value
  }
  if (typeof value === 'number' || typeof value === 'boolean') {
    return String(value)
  }
  if (Array.isArray(value)) {
    return value.map(formatValue).filter((item) => item !== '').join(', ')
  }
  try {
    return JSON.stringify(value)
  } catch {
    return String(value)
  }
}

/** What identifies a call in one line: the title of a created task, the id of an updated one. */
const PRIMARY_ARGUMENT: Record<string, string> = {
  create_task: 'title',
  update_task: 'id',
  delete_task: 'id',
  set_task_status: 'id',
  get_task: 'id',
}

/**
 * A short summary of an action's arguments: the primary argument for known tools (the title of
 * a created task), otherwise the non-empty arguments as `key: value` pairs.
 */
export function summarizeArguments(action: AssistantAction): string {
  const args = actionArguments(action)
  if (!args) {
    return ''
  }

  const primary = PRIMARY_ARGUMENT[action.toolName]
  if (primary && args[primary] !== undefined && args[primary] !== null) {
    const extra = action.toolName === 'set_task_status' && args.status ? ` → ${formatValue(args.status)}` : ''
    return `${formatValue(args[primary])}${extra}`
  }

  return Object.entries(args)
    .filter(([, value]) => value !== null && value !== undefined && formatValue(value) !== '')
    .map(([key, value]) => `${key}: ${formatValue(value)}`)
    .join(', ')
}

/** Every argument as `key: value` lines, for the pending card (readable form). */
export function argumentLines(action: AssistantAction): { key: string; value: string }[] {
  const args = actionArguments(action)
  if (!args) {
    return []
  }
  return Object.entries(args)
    .filter(([, value]) => value !== null && value !== undefined)
    .map(([key, value]) => ({ key, value: formatValue(value) }))
}

/**
 * The error messages of an action. Only a failed action has them: its stored `errors` object
 * (the same `{ field: [messages] }` shape as a validation problem details), or, when there are
 * none, the failure message of its result. A successful or pending action never shows an error,
 * even though its result JSON also carries a `message` (`ToolJson.SerializeResult`).
 */
export function actionErrorMessages(action: AssistantAction): string[] {
  if (action.status !== 'failed' && action.status !== 'approvalFailed') {
    return []
  }

  const messages: string[] = []

  const errors = action.errors
  if (errors !== null && typeof errors === 'object' && !Array.isArray(errors)) {
    for (const [field, value] of Object.entries(errors as Record<string, unknown>)) {
      for (const message of Array.isArray(value) ? value : [value]) {
        const text = formatValue(message)
        if (text !== '') {
          messages.push(field === 'body' || field === 'tool' ? text : `${field}: ${text}`)
        }
      }
    }
  }

  if (messages.length === 0) {
    const result = action.result
    if (result !== null && typeof result === 'object' && 'message' in result) {
      const text = formatValue((result as { message?: unknown }).message)
      if (text !== '') {
        messages.push(text)
      }
    }
  }

  return messages
}

/** The result message of an action (the server's short, safe line). */
export function actionResultMessage(action: AssistantAction): string | null {
  const result = action.result
  if (result !== null && typeof result === 'object' && 'message' in result) {
    const text = formatValue((result as { message?: unknown }).message)
    return text === '' ? null : text
  }
  return null
}

export type ActionTone = 'success' | 'failure' | 'pending' | 'neutral'

/** The badge and tone of an action status. */
export function statusBadge(status: AssistantActionStatus): { label: string; tone: ActionTone } {
  switch (status) {
    case 'executed':
      return { label: 'Done', tone: 'success' }
    case 'approvedExecuted':
      return { label: 'Approved and done', tone: 'success' }
    case 'failed':
      return { label: 'Failed', tone: 'failure' }
    case 'approvalFailed':
      return { label: 'Approval failed', tone: 'failure' }
    case 'rejected':
      return { label: 'Rejected', tone: 'neutral' }
    case 'pendingApproval':
      return { label: 'Waiting for your approval', tone: 'pending' }
  }
}

/** True for the states that can still be decided. */
export function isPendingAction(action: AssistantAction): boolean {
  return action.status === 'pendingApproval'
}

/** The tool whose call only saves a calendar proposal (nothing reaches Google). */
export const CALENDAR_PROPOSAL_TOOL = 'propose_calendar_event'

const GUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

/**
 * The id of the calendar proposal an executed `propose_calendar_event` action saved, taken from its
 * result data (`{ proposalId, status, start, end, conflictCount, conflictCheck }`), or null when the
 * action is not that tool, did not execute, or the id is missing or not a GUID.
 */
export function calendarProposalId(action: AssistantAction): string | null {
  if (action.toolName !== CALENDAR_PROPOSAL_TOOL) {
    return null
  }
  if (action.status !== 'executed' && action.status !== 'approvedExecuted') {
    return null
  }

  const result = action.result
  if (result === null || typeof result !== 'object') {
    return null
  }

  const data = (result as { data?: unknown }).data
  if (data === null || typeof data !== 'object') {
    return null
  }

  const proposalId = (data as { proposalId?: unknown }).proposalId
  return typeof proposalId === 'string' && GUID_PATTERN.test(proposalId) ? proposalId : null
}

/** The badge of an action: a calendar proposal is "Proposal saved", never "Done". */
export function actionBadge(action: AssistantAction): { label: string; tone: ActionTone } {
  return calendarProposalId(action) !== null
    ? { label: 'Proposal saved', tone: 'success' }
    : statusBadge(action.status)
}

/** The tool that saves a note to memory (D-015): approval required, shown as its own card. */
export const REMEMBER_TOOL = 'remember'

/** The categories of a memory note in words (the wire values are camelCase). */
const MEMORY_CATEGORY_WORDS: Record<string, string> = {
  preference: 'Preference',
  person: 'Person',
  routine: 'Routine',
  other: 'Other',
}

/** The category of a `remember` call in words ("Preference"), or the raw value, or null. */
export function rememberCategory(action: AssistantAction): string | null {
  if (action.toolName !== REMEMBER_TOOL) {
    return null
  }
  const value = actionArguments(action)?.category
  if (typeof value !== 'string' || value === '') {
    return null
  }
  return MEMORY_CATEGORY_WORDS[value] ?? value
}

/** The exact text of a `remember` call (the note to save), or null. */
export function rememberText(action: AssistantAction): string | null {
  if (action.toolName !== REMEMBER_TOOL) {
    return null
  }
  const value = actionArguments(action)?.text
  return typeof value === 'string' && value !== '' ? value : null
}
