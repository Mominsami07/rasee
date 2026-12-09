/**
 * Typed client for the Assistant API
 * (`backend/src/PersonalExecutive.Api/Modules/Assistant/AssistantEndpoints.cs` and
 * `AssistantActionEndpoints.cs`).
 *
 * The DTOs mirror the C# records of `AssistantDtos.cs` and `AssistantActionDtos.cs`: camelCase
 * JSON, enums as camelCase strings (`pendingApproval`, `approvedExecuted`, `requiresApproval`),
 * and the JSON columns (`arguments`, `result`, `errors`) as arbitrary JSON values.
 * Every function throws `ApiError` on failure (see `http.ts`).
 */

import { requestJson, type ApiRequestOptions } from './http'

/** `ConversationRole` of the backend. */
export type ConversationRole = 'user' | 'assistant' | 'tool'

/** `AssistantActionStatus`: the lifecycle of one tool call (a card in the chat). */
export type AssistantActionStatus =
  | 'executed'
  | 'failed'
  | 'pendingApproval'
  | 'approvedExecuted'
  | 'approvalFailed'
  | 'rejected'

/** `ToolRisk`: how dangerous a tool call is. */
export type ToolRisk = 'read' | 'write' | 'requiresApproval'

/** `AiProviderStatus`: whether the assistant can be used, the model and, if not, why. */
export interface AiProviderStatus {
  configured: boolean
  model: string
  reason: string | null
}

/** One tool call of a stored assistant message. */
export interface ToolCallDto {
  id: string
  name: string
  argumentsJson: string
}

/** A stored message; `toolCalls` only on assistant messages, `toolCallId` only on tool messages. */
export interface MessageResponse {
  id: string
  sequence: number
  role: ConversationRole
  content: string | null
  toolCalls: ToolCallDto[] | null
  toolCallId: string | null
  createdAtUtc: string
}

/** One recorded tool action: the card data. `arguments`, `result` and `errors` are stored JSON. */
export interface AssistantAction {
  id: string
  conversationId: string
  messageId: string
  toolCallId: string
  toolName: string
  arguments: unknown
  risk: ToolRisk
  status: AssistantActionStatus
  result: unknown
  errors: unknown
  description: string | null
  createdAtUtc: string
  decidedAtUtc: string | null
}

/** An item of the conversation list (newest changed first). */
export interface ConversationSummary {
  id: string
  title: string
  createdAtUtc: string
  updatedAtUtc: string
}

/** A conversation with its messages in order and its actions (newest first). */
export interface Conversation {
  id: string
  title: string
  createdAtUtc: string
  updatedAtUtc: string
  messages: MessageResponse[]
  actions: AssistantAction[]
}

/** Everything one turn stored. The assistant never claims more than these records show. */
export interface SendMessageResponse {
  userMessage: MessageResponse
  assistantMessage: MessageResponse
  assistantMessages: MessageResponse[]
  actions: AssistantAction[]
}

/** The backend's limit for one message (`AssistantValidators.MessageMaxLength`). */
export const MESSAGE_MAX_LENGTH = 8000

export type AssistantApiOptions = Pick<ApiRequestOptions, 'fetchImpl' | 'signal'>

export async function getAssistantStatus(
  options: AssistantApiOptions = {},
): Promise<AiProviderStatus> {
  return requestJson<AiProviderStatus>('/assistant/status', options)
}

export async function listConversations(
  options: AssistantApiOptions = {},
): Promise<ConversationSummary[]> {
  return requestJson<ConversationSummary[]>('/assistant/conversations', options)
}

/** Creates a conversation; without a title it takes the first user message's as its own. */
export async function createConversation(
  title?: string | null,
  options: AssistantApiOptions = {},
): Promise<Conversation> {
  const trimmed = title?.trim() ?? ''
  return requestJson<Conversation>('/assistant/conversations', {
    method: 'POST',
    // The whole body is optional on the server; send nothing when there is no title.
    ...(trimmed === '' ? {} : { body: { title: trimmed } }),
    ...options,
  })
}

export async function getConversation(
  id: string,
  options: AssistantApiOptions = {},
): Promise<Conversation> {
  return requestJson<Conversation>(`/assistant/conversations/${encodeURIComponent(id)}`, options)
}

export async function deleteConversation(
  id: string,
  options: AssistantApiOptions = {},
): Promise<void> {
  await requestJson<void>(`/assistant/conversations/${encodeURIComponent(id)}`, {
    method: 'DELETE',
    ...options,
  })
}

/** Sends one user message; the answer holds every message and action the turn stored. */
export async function sendMessage(
  conversationId: string,
  content: string,
  options: AssistantApiOptions = {},
): Promise<SendMessageResponse> {
  return requestJson<SendMessageResponse>(
    `/assistant/conversations/${encodeURIComponent(conversationId)}/messages`,
    { method: 'POST', body: { content }, ...options },
  )
}

/** Every recorded action of a conversation, newest first. */
export async function listActions(
  conversationId: string,
  options: AssistantApiOptions = {},
): Promise<AssistantAction[]> {
  return requestJson<AssistantAction[]>(
    `/assistant/conversations/${encodeURIComponent(conversationId)}/actions`,
    options,
  )
}

/**
 * Approves a pending action: the server executes the stored arguments exactly once.
 * A 409 means the action was already decided (see `api.isConflict`).
 */
export async function approveAction(
  actionId: string,
  options: AssistantApiOptions = {},
): Promise<AssistantAction> {
  return requestJson<AssistantAction>(`/assistant/actions/${encodeURIComponent(actionId)}/approve`, {
    method: 'POST',
    ...options,
  })
}

/** Rejects a pending action; nothing is executed. A 409 means it was already decided. */
export async function rejectAction(
  actionId: string,
  options: AssistantApiOptions = {},
): Promise<AssistantAction> {
  return requestJson<AssistantAction>(`/assistant/actions/${encodeURIComponent(actionId)}/reject`, {
    method: 'POST',
    ...options,
  })
}
