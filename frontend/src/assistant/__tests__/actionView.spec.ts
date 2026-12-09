import { describe, expect, it } from 'vitest'
import type { AssistantAction, MessageResponse } from '../../services/assistantApi'
import {
  actionErrorMessages,
  actionResultMessage,
  buildTimeline,
  isChatBubble,
  statusBadge,
  summarizeArguments,
} from '../actionView'

const conversationId = '11111111-1111-1111-1111-111111111111'
const messageId = '33333333-3333-3333-3333-333333333333'

/**
 * An action as the API returns it. `result` and `errors` are the stored JSON of
 * `ToolJson.SerializeResult` / `ToolJson.SerializeErrors`:
 * `{ "status": "succeeded"|"pending_approval"|"failed", "actionId", "data"?, "errors"?, "message" }`
 * and `{ field: [messages] }`.
 */
function makeAction(overrides: Partial<AssistantAction> = {}): AssistantAction {
  return {
    id: '22222222-2222-2222-2222-222222222222',
    conversationId,
    messageId,
    toolCallId: 'call_a',
    toolName: 'create_task',
    arguments: {},
    risk: 'write',
    status: 'executed',
    result: null,
    errors: null,
    description: null,
    createdAtUtc: '2026-12-08T10:00:00Z',
    decidedAtUtc: null,
    ...overrides,
  }
}

// The real shape of an executed action (ToolJson.SerializeResult with a success).
const executedCreateTask = makeAction({
  toolName: 'create_task',
  status: 'executed',
  arguments: { title: 'Buy milk', description: null, priority: null, status: null, dueDate: null, categoryName: null },
  result: {
    status: 'succeeded',
    actionId: '22222222-2222-2222-2222-222222222222',
    data: { id: 'aaaaaaaa-0000-0000-0000-000000000001', title: 'Buy milk' },
    message: "Task 'Buy milk' created with id 'aaaaaaaa-0000-0000-0000-000000000001'.",
  },
  errors: null,
})

// The real shape of a pending approval action (PrepareForApproval -> PendingApproval message).
const pendingDeleteTask = makeAction({
  toolName: 'delete_task',
  risk: 'requiresApproval',
  status: 'pendingApproval',
  arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001' },
  result: {
    status: 'pending_approval',
    actionId: '22222222-2222-2222-2222-222222222222',
    message: "Delete task 'Buy milk' (aaaaaaaa-0000-0000-0000-000000000001)?",
  },
  errors: null,
  description: "Delete task 'Buy milk' (aaaaaaaa-0000-0000-0000-000000000001)?",
})

// The real shape of a failed action (validation errors stored in both columns).
const failedCreateTask = makeAction({
  toolName: 'create_task',
  status: 'failed',
  arguments: { title: '', description: null, priority: null, status: null, dueDate: null, categoryName: null },
  result: {
    status: 'failed',
    actionId: '22222222-2222-2222-2222-222222222222',
    errors: { title: ['Title is required.'] },
    message: 'The arguments are invalid.',
  },
  errors: { title: ['Title is required.'] },
})

describe('actionErrorMessages', () => {
  it('never reports the success message of an executed action as an error', () => {
    expect(actionErrorMessages(executedCreateTask)).toEqual([])
    expect(actionResultMessage(executedCreateTask)).toBe(
      "Task 'Buy milk' created with id 'aaaaaaaa-0000-0000-0000-000000000001'.",
    )
  })

  it('never reports a pending action as an error', () => {
    expect(actionErrorMessages(pendingDeleteTask)).toEqual([])
    expect(actionResultMessage(pendingDeleteTask)).toBe(
      "Delete task 'Buy milk' (aaaaaaaa-0000-0000-0000-000000000001)?",
    )
  })

  it('shows the stored field errors of a failed action', () => {
    expect(actionErrorMessages(failedCreateTask)).toEqual(['title: Title is required.'])
  })

  it('falls back to the failure message of the result when there are no field errors', () => {
    const failed = makeAction({
      status: 'failed',
      result: { status: 'failed', actionId: 'x', message: 'An internal error occurred.' },
      errors: null,
    })
    expect(actionErrorMessages(failed)).toEqual(['An internal error occurred.'])
  })

  it('shows the errors of an approval that failed later', () => {
    const approvalFailed = makeAction({
      toolName: 'delete_task',
      risk: 'requiresApproval',
      status: 'approvalFailed',
      result: { status: 'failed', actionId: 'x', message: 'The task no longer exists.' },
      errors: { id: ['The task no longer exists.'] },
    })
    expect(actionErrorMessages(approvalFailed)).toEqual(['id: The task no longer exists.'])
  })

  it('shows nothing for an approved or rejected action', () => {
    expect(
      actionErrorMessages(
        makeAction({
          status: 'approvedExecuted',
          result: { status: 'succeeded', actionId: 'x', message: 'Deleted.' },
        }),
      ),
    ).toEqual([])
    expect(actionErrorMessages(makeAction({ status: 'rejected' }))).toEqual([])
  })
})

describe('summarizeArguments', () => {
  it('uses the title for a created task and the id for an updated one', () => {
    expect(summarizeArguments(executedCreateTask)).toBe('Buy milk')
    expect(summarizeArguments(pendingDeleteTask)).toBe('aaaaaaaa-0000-0000-0000-000000000001')
    expect(
      summarizeArguments(makeAction({ toolName: 'set_task_status', arguments: { id: 'abc', status: 'done' } })),
    ).toBe('abc → done')
  })

  it('lists the non-empty arguments of an unknown tool', () => {
    expect(
      summarizeArguments(makeAction({ toolName: 'list_tasks', arguments: { status: 'todo', search: null } })),
    ).toBe('status: todo')
  })
})

describe('statusBadge', () => {
  it('maps every status to its label and tone', () => {
    expect(statusBadge('executed')).toEqual({ label: 'Done', tone: 'success' })
    expect(statusBadge('approvedExecuted')).toEqual({ label: 'Approved and done', tone: 'success' })
    expect(statusBadge('failed')).toEqual({ label: 'Failed', tone: 'failure' })
    expect(statusBadge('approvalFailed')).toEqual({ label: 'Approval failed', tone: 'failure' })
    expect(statusBadge('rejected')).toEqual({ label: 'Rejected', tone: 'neutral' })
    expect(statusBadge('pendingApproval')).toEqual({ label: 'Waiting for your approval', tone: 'pending' })
  })
})

function makeMessage(overrides: Partial<MessageResponse> = {}): MessageResponse {
  return {
    id: '44444444-4444-4444-4444-444444444444',
    sequence: 1,
    role: 'user',
    content: 'Hello',
    toolCalls: null,
    toolCallId: null,
    createdAtUtc: '2026-12-08T10:00:00Z',
    ...overrides,
  }
}

describe('isChatBubble', () => {
  it('keeps user and text assistant messages and hides tool messages', () => {
    expect(isChatBubble(makeMessage())).toBe(true)
    expect(isChatBubble(makeMessage({ role: 'assistant', content: 'Hi' }))).toBe(true)
    expect(isChatBubble(makeMessage({ role: 'tool', content: '{"status":"failed"}', toolCallId: 'call_a' }))).toBe(false)
    expect(
      isChatBubble(
        makeMessage({
          role: 'assistant',
          content: null,
          toolCalls: [{ id: 'call_a', name: 'delete_task', argumentsJson: '{}' }],
        }),
      ),
    ).toBe(false)
  })
})

describe('buildTimeline', () => {
  it('puts the card of an action after the assistant message that requested it', () => {
    const user = makeMessage({ id: 'm1', sequence: 1, role: 'user', content: 'Delete it' })
    const call = makeMessage({
      id: messageId,
      sequence: 2,
      role: 'assistant',
      content: null,
      toolCalls: [{ id: 'call_a', name: 'delete_task', argumentsJson: '{}' }],
    })
    const tool = makeMessage({ id: 'm3', sequence: 3, role: 'tool', content: '{}', toolCallId: 'call_a' })
    const answer = makeMessage({ id: 'm4', sequence: 4, role: 'assistant', content: 'Waiting for you.' })

    const timeline = buildTimeline([user, call, tool, answer], [pendingDeleteTask])

    expect(timeline.map((item) => item.kind)).toEqual(['message', 'action', 'message'])
    expect(timeline[1]).toMatchObject({ kind: 'action', action: { id: pendingDeleteTask.id } })
  })

  it('keeps several actions of one message in creation order', () => {
    const call = makeMessage({ id: messageId, sequence: 1, role: 'assistant', content: null })
    const older = makeAction({ id: 'a', createdAtUtc: '2026-12-08T10:00:00Z' })
    const newer = makeAction({ id: 'b', createdAtUtc: '2026-12-08T10:00:01Z' })

    const timeline = buildTimeline([call], [newer, older])

    expect(timeline.map((item) => (item.kind === 'action' ? item.action.id : item.key))).toEqual(['a', 'b'])
  })
})
