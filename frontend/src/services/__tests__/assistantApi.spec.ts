import { describe, expect, it, vi } from 'vitest'
import { ApiError } from '../http'
import {
  approveAction,
  createConversation,
  deleteConversation,
  getAssistantStatus,
  getConversation,
  listActions,
  listConversations,
  rejectAction,
  sendMessage,
  type AssistantAction,
  type Conversation,
} from '../assistantApi'

function jsonResponse(status: number, body: unknown): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as unknown as Response
}

const conversationId = '11111111-1111-1111-1111-111111111111'
const actionId = '22222222-2222-2222-2222-222222222222'

const action: AssistantAction = {
  id: actionId,
  conversationId,
  messageId: '33333333-3333-3333-3333-333333333333',
  toolCallId: 'call_a',
  toolName: 'delete_task',
  arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001' },
  risk: 'requiresApproval',
  status: 'pendingApproval',
  result: null,
  errors: null,
  description: 'Waiting for the user.',
  createdAtUtc: '2026-12-08T10:00:00Z',
  decidedAtUtc: null,
}

const conversation: Conversation = {
  id: conversationId,
  title: 'Plan my day',
  createdAtUtc: '2026-12-08T10:00:00Z',
  updatedAtUtc: '2026-12-08T10:05:00Z',
  messages: [
    {
      id: '44444444-4444-4444-4444-444444444444',
      sequence: 1,
      role: 'user',
      content: 'Plan my day',
      toolCalls: null,
      toolCallId: null,
      createdAtUtc: '2026-12-08T10:00:00Z',
    },
  ],
  actions: [action],
}

describe('assistantApi', () => {
  it('reads the provider status', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(200, { configured: false, model: 'subq-savant-1.4', reason: 'No API key.' }),
    )

    const status = await getAssistantStatus({ fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/assistant/status')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('GET')
    expect(status).toEqual({ configured: false, model: 'subq-savant-1.4', reason: 'No API key.' })
  })

  it('lists conversations and reads one conversation with its actions', async () => {
    const summary = { id: conversationId, title: 'Plan my day', createdAtUtc: '', updatedAtUtc: '' }
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, [summary]))
      .mockResolvedValueOnce(jsonResponse(200, conversation))

    await expect(listConversations({ fetchImpl: fetchMock })).resolves.toEqual([summary])
    const loaded = await getConversation(conversationId, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/assistant/conversations')
    expect(fetchMock.mock.calls[1][0]).toBe(`/api/assistant/conversations/${conversationId}`)
    expect(loaded.actions[0].status).toBe('pendingApproval')
    expect(loaded.actions[0].risk).toBe('requiresApproval')
  })

  it('creates a conversation without a body when there is no title', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, conversation))

    await createConversation(undefined, { fetchImpl: fetchMock })

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/assistant/conversations')
    expect(init.method).toBe('POST')
    expect(init.body).toBeUndefined()
  })

  it('creates a conversation with a trimmed title', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, conversation))

    await createConversation('  Plan my day  ', { fetchImpl: fetchMock })

    const [, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(JSON.parse(String(init.body))).toEqual({ title: 'Plan my day' })
  })

  it('deletes a conversation with DELETE and returns nothing for a 204', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 204,
      json: async () => {
        throw new SyntaxError('No content')
      },
    } as unknown as Response)

    await expect(deleteConversation(conversationId, { fetchImpl: fetchMock })).resolves.toBeUndefined()
    expect(fetchMock.mock.calls[0][0]).toBe(`/api/assistant/conversations/${conversationId}`)
    expect(fetchMock.mock.calls[0][1]?.method).toBe('DELETE')
  })

  it('sends a message with the content in the body and returns the stored turn', async () => {
    const userMessage = conversation.messages[0]
    const assistantMessage = { ...userMessage, id: '55555555-5555-5555-5555-555555555555', sequence: 2, role: 'assistant' as const, content: 'Done.' }
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(200, {
        userMessage,
        assistantMessage,
        assistantMessages: [assistantMessage],
        actions: [action],
      }),
    )

    const response = await sendMessage(conversationId, 'Hello', { fetchImpl: fetchMock })

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe(`/api/assistant/conversations/${conversationId}/messages`)
    expect(init.method).toBe('POST')
    expect(JSON.parse(String(init.body))).toEqual({ content: 'Hello' })
    expect(response.actions).toHaveLength(1)
    expect(response.assistantMessage.content).toBe('Done.')
  })

  it('lists the actions of a conversation', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, [action]))

    const actions = await listActions(conversationId, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe(`/api/assistant/conversations/${conversationId}/actions`)
    expect(actions[0].toolName).toBe('delete_task')
  })

  it('approves and rejects with POST and no body', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, { ...action, status: 'approvedExecuted' }))
      .mockResolvedValueOnce(jsonResponse(200, { ...action, status: 'rejected' }))

    const approved = await approveAction(actionId, { fetchImpl: fetchMock })
    const rejected = await rejectAction(actionId, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe(`/api/assistant/actions/${actionId}/approve`)
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(fetchMock.mock.calls[0][1]?.body).toBeUndefined()
    expect(fetchMock.mock.calls[1][0]).toBe(`/api/assistant/actions/${actionId}/reject`)
    expect(approved.status).toBe('approvedExecuted')
    expect(rejected.status).toBe('rejected')
  })

  it('maps a 400 problem details to an ApiError with every field error', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { content: ['Message content is required.'] },
      }),
    )

    const error = (await sendMessage(conversationId, ' ', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(400)
    expect(error.isValidation).toBe(true)
    expect(error.errors.content).toEqual(['Message content is required.'])
  })

  it('keeps the 503 detail of an unconfigured provider', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(503, {
        title: 'AI assistant is not configured.',
        status: 503,
        detail: 'Set Ai:ApiKey to use the assistant.',
      }),
    )

    const error = (await sendMessage(conversationId, 'Hi', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(503)
    expect(error.title).toBe('AI assistant is not configured.')
    expect(error.detail).toBe('Set Ai:ApiKey to use the assistant.')
  })

  it('keeps the 409 of an already decided action', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'Action is not pending approval.',
        status: 409,
        detail: 'The action was already approved or rejected; it cannot be decided again.',
      }),
    )

    const error = (await approveAction(actionId, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(409)
    expect(error.title).toBe('Action is not pending approval.')
  })
})
