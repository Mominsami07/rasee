/**
 * Typed client for the Gmail reads, the email AI and the draft approval
 * (`backend/src/PersonalExecutive.Api/Modules/Gmail/GmailEndpoints.cs` and `GmailAiEndpoints.cs`).
 *
 * The DTOs mirror the C# records of `GmailModels.cs`, `EmailDtos.cs` and `EmailAiModels.cs`:
 * camelCase JSON, `importance.level` a string (`high|normal|low`), `bodySource`
 * (`plain|html_stripped|none`), `status` of a draft a string
 * (`proposed|approving|created|failed|rejected`) and `date`/`createdAt` ISO timestamps.
 *
 * The email content is untrusted data: these functions only move it, they never interpret it.
 * Every function throws `ApiError` on failure (see `http.ts`); the summary GETs answer null on a
 * 404 (no stored summary yet).
 */

import { requestJson, ApiError, type ApiRequestOptions } from './http'
import type { Task } from './tasksApi'

/** What a client can say about its data: `fake` means demo data, `live` a real Gmail call. */
export type GmailMode = 'fake' | 'live'

/** A sender or recipient: the display name (may be empty) and the address. */
export interface GmailAddress {
  name: string
  address: string
}

/** The local importance (no AI): the level and the reasons of every rule that fired. */
export interface GmailImportance {
  level: 'high' | 'normal' | 'low'
  reasons: string[]
}

/** An attachment's metadata only (it is never downloaded by the app). */
export interface GmailAttachment {
  filename: string
  mimeType: string
  size: number
}

/** One message in a list: metadata and headers only, no body. */
export interface GmailListItem {
  id: string
  threadId: string
  from: GmailAddress
  subject: string
  date: string
  snippet: string
  labels: string[]
  unread: boolean
  importance: GmailImportance
}

/** Where the body text came from: the plain part, the stripped HTML, or nothing readable. */
export type GmailBodySource = 'plain' | 'html_stripped' | 'none'

/** One message, read: the list fields plus recipients, plain text body and attachments. */
export interface GmailMessageDetail {
  id: string
  threadId: string
  from: GmailAddress
  to: GmailAddress[]
  cc: GmailAddress[]
  subject: string
  date: string
  snippet: string
  labels: string[]
  unread: boolean
  importance: GmailImportance
  bodyText: string
  bodySource: GmailBodySource
  bodyTruncated: boolean
  attachments: GmailAttachment[]
  messageIdHeader: string | null
}

/** A thread: its messages, oldest first. */
export interface GmailThread {
  id: string
  messages: GmailMessageDetail[]
}

/** `GET /api/gmail/messages`: the mode, the page and the cursor for the next page. */
export interface GmailListResponse {
  mode: GmailMode
  items: GmailListItem[]
  nextPageToken: string | null
}

/** `GET /api/gmail/messages/{id}`. */
export interface GmailMessageResponse {
  mode: GmailMode
  item: GmailMessageDetail
}

/** `GET /api/gmail/threads/{id}`. */
export interface GmailThreadResponse {
  mode: GmailMode
  item: GmailThread
}

/** A stored summary: the text, the model that wrote it, when and the client's mode. */
export interface EmailSummaryResponse {
  summary: string
  model: string
  createdAt: string
  mode: GmailMode
}

/** One proposed action item: nothing exists until it is accepted. */
export interface ActionItemDto {
  title: string
  dueDate: string | null
  notes: string | null
}

/** The proposals of one message and the client's mode. */
export interface ActionItemsResponse {
  mode: GmailMode
  items: ActionItemDto[]
}

/** Body of `POST /api/gmail/action-items/accept` (the user's explicit approval). */
export interface AcceptActionItemRequest {
  title: string
  dueDate?: string | null
  notes?: string | null
  sourceMessageId: string
}

/** The lifecycle of one local draft (the backend's `EmailDraftStatus`). */
export type EmailDraftStatus = 'proposed' | 'approving' | 'created' | 'failed' | 'rejected'

/** A local reply draft; it reaches Gmail only through `approveDraft`. */
export interface EmailDraftResponse {
  id: string
  threadId: string
  inReplyToMessageId: string
  to: string
  subject: string
  body: string
  status: EmailDraftStatus
  createdAt: string
}

/** The honest outcome of an approve or reject: created only when Gmail confirmed it. */
export interface EmailDraftDecisionResponse {
  id: string
  status: EmailDraftStatus
  gmailDraftId: string | null
  errorCode: string | null
  message: string
}

/** Body of `PUT /api/gmail/drafts/{id}`. */
export interface UpdateEmailDraftRequest {
  to: string
  subject: string
  body: string
}

/** Filters of `GET /api/gmail/messages`; empty values are not sent. */
export interface GmailListQuery {
  q?: string | null
  label?: string | null
  max?: number | null
  pageToken?: string | null
}

export type GmailApiOptions = Pick<ApiRequestOptions, 'fetchImpl' | 'signal'>

function path(segment: string): string {
  return encodeURIComponent(segment)
}

/** Reads one optional resource: a 404 is "nothing stored yet" (null), anything else throws. */
async function orNullOn404<T>(promise: Promise<T>): Promise<T | null> {
  try {
    return await promise
  } catch (caught) {
    if (caught instanceof ApiError && caught.status === 404) {
      return null
    }
    throw caught
  }
}

export async function listMessages(
  query: GmailListQuery = {},
  options: GmailApiOptions = {},
): Promise<GmailListResponse> {
  return requestJson<GmailListResponse>('/gmail/messages', {
    query: { q: query.q, label: query.label, max: query.max, pageToken: query.pageToken },
    ...options,
  })
}

export async function getMessage(
  id: string,
  options: GmailApiOptions = {},
): Promise<GmailMessageResponse> {
  return requestJson<GmailMessageResponse>(`/gmail/messages/${path(id)}`, options)
}

export async function getThread(
  id: string,
  options: GmailApiOptions = {},
): Promise<GmailThreadResponse> {
  return requestJson<GmailThreadResponse>(`/gmail/threads/${path(id)}`, options)
}

/** Summarizes one message with the AI and stores the summary. */
export async function summarizeMessage(
  id: string,
  options: GmailApiOptions = {},
): Promise<EmailSummaryResponse> {
  return requestJson<EmailSummaryResponse>(`/gmail/messages/${path(id)}/summary`, {
    method: 'POST',
    ...options,
  })
}

/** The latest stored summary of one message, or null when none exists yet (404). */
export async function getMessageSummary(
  id: string,
  options: GmailApiOptions = {},
): Promise<EmailSummaryResponse | null> {
  return orNullOn404(
    requestJson<EmailSummaryResponse>(`/gmail/messages/${path(id)}/summary`, options),
  )
}

/** Summarizes one thread with the AI and stores the summary. */
export async function summarizeThread(
  id: string,
  options: GmailApiOptions = {},
): Promise<EmailSummaryResponse> {
  return requestJson<EmailSummaryResponse>(`/gmail/threads/${path(id)}/summary`, {
    method: 'POST',
    ...options,
  })
}

/** The latest stored summary of one thread, or null when none exists yet (404). */
export async function getThreadSummary(
  id: string,
  options: GmailApiOptions = {},
): Promise<EmailSummaryResponse | null> {
  return orNullOn404(
    requestJson<EmailSummaryResponse>(`/gmail/threads/${path(id)}/summary`, options),
  )
}

/** Proposes action items of one message (nothing is stored or created). */
export async function proposeActionItems(
  id: string,
  options: GmailApiOptions = {},
): Promise<ActionItemsResponse> {
  return requestJson<ActionItemsResponse>(`/gmail/messages/${path(id)}/action-items`, {
    method: 'POST',
    ...options,
  })
}

/** Accepts one proposal: creates exactly one task (the explicit user approval). */
export async function acceptActionItem(
  request: AcceptActionItemRequest,
  options: GmailApiOptions = {},
): Promise<Task> {
  return requestJson<Task>('/gmail/action-items/accept', {
    method: 'POST',
    body: {
      title: request.title,
      dueDate: request.dueDate ?? null,
      notes: request.notes ?? null,
      sourceMessageId: request.sourceMessageId,
    },
    ...options,
  })
}

/** Asks the AI for a reply draft of one message: a local draft in status `proposed`. */
export async function suggestReplyDraft(
  messageId: string,
  options: GmailApiOptions = {},
): Promise<EmailDraftResponse> {
  return requestJson<EmailDraftResponse>(`/gmail/messages/${path(messageId)}/reply-draft`, {
    method: 'POST',
    ...options,
  })
}

/** The local drafts, newest first, optionally one status. */
export async function listDrafts(
  status?: EmailDraftStatus | null,
  options: GmailApiOptions = {},
): Promise<EmailDraftResponse[]> {
  return requestJson<EmailDraftResponse[]>('/gmail/drafts', {
    query: { status: status ?? undefined },
    ...options,
  })
}

export async function getDraft(
  id: string,
  options: GmailApiOptions = {},
): Promise<EmailDraftResponse> {
  return requestJson<EmailDraftResponse>(`/gmail/drafts/${path(id)}`, options)
}

/** Edits a proposed draft; a 400 carries every field error, a 409 means it is not proposed. */
export async function updateDraft(
  id: string,
  request: UpdateEmailDraftRequest,
  options: GmailApiOptions = {},
): Promise<EmailDraftResponse> {
  return requestJson<EmailDraftResponse>(`/gmail/drafts/${path(id)}`, {
    method: 'PUT',
    body: request,
    ...options,
  })
}

/**
 * The one Gmail write: creates the draft in Gmail exactly once. It is never sent.
 * Call it only from an explicit confirmation. A 409 means it was already decided.
 */
export async function approveDraft(
  id: string,
  options: GmailApiOptions = {},
): Promise<EmailDraftDecisionResponse> {
  return requestJson<EmailDraftDecisionResponse>(`/gmail/drafts/${path(id)}/approve`, {
    method: 'POST',
    ...options,
  })
}

/** Rejects a proposed draft: nothing is created in Gmail. A 409 means it was already decided. */
export async function rejectDraft(
  id: string,
  options: GmailApiOptions = {},
): Promise<EmailDraftDecisionResponse> {
  return requestJson<EmailDraftDecisionResponse>(`/gmail/drafts/${path(id)}/reject`, {
    method: 'POST',
    ...options,
  })
}
