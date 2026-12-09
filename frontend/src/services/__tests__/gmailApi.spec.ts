import { describe, expect, it, vi } from 'vitest'
import { ApiError } from '../http'
import {
  acceptActionItem,
  approveDraft,
  getDraft,
  getMessage,
  getMessageSummary,
  getThread,
  getThreadSummary,
  listDrafts,
  listMessages,
  proposeActionItems,
  rejectDraft,
  suggestReplyDraft,
  summarizeMessage,
  summarizeThread,
  updateDraft,
  type EmailDraftResponse,
  type EmailSummaryResponse,
  type GmailListResponse,
  type GmailMessageDetail,
} from '../gmailApi'
import type { Task } from '../tasksApi'

function jsonResponse(status: number, body: unknown): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as unknown as Response
}

const message: GmailMessageDetail = {
  id: 'msg1',
  threadId: 'thr1',
  from: { name: 'Ada Example', address: 'ada@example.com' },
  to: [{ name: '', address: 'owner@example.com' }],
  cc: [],
  subject: 'Quarterly numbers',
  date: '2026-12-08T09:00:00Z',
  snippet: 'Here are the numbers',
  labels: ['INBOX', 'UNREAD'],
  unread: true,
  importance: { level: 'high', reasons: ['unread'] },
  bodyText: 'Hello,\nHere are the numbers.',
  bodySource: 'plain',
  bodyTruncated: false,
  attachments: [],
  messageIdHeader: '<abc@example.com>',
}

const summary: EmailSummaryResponse = {
  summary: 'The sender shares the quarterly numbers.',
  model: 'subq-savant-1.4',
  createdAt: '2026-12-08T10:00:00Z',
  mode: 'fake',
}

const draft: EmailDraftResponse = {
  id: '11111111-1111-1111-1111-111111111111',
  threadId: 'thr1',
  inReplyToMessageId: 'msg1',
  to: 'ada@example.com',
  subject: 'Re: Quarterly numbers',
  body: 'Thanks, I will look at them.',
  status: 'proposed',
  createdAt: '2026-12-08T10:00:00Z',
}

const task: Task = {
  id: '22222222-2222-2222-2222-222222222222',
  title: 'Review the numbers',
  description: null,
  status: 'todo',
  priority: 'medium',
  dueDate: '2026-12-10',
  categoryId: null,
  categoryName: null,
  createdAtUtc: '2026-12-08T10:00:00Z',
  updatedAtUtc: '2026-12-08T10:00:00Z',
  completedAtUtc: null,
  isOverdue: false,
}

describe('gmailApi reads', () => {
  it('lists messages with the query, label, size and page token', async () => {
    const page: GmailListResponse = {
      mode: 'fake',
      items: [
        {
          id: 'msg1',
          threadId: 'thr1',
          from: { name: 'Ada Example', address: 'ada@example.com' },
          subject: 'Quarterly numbers',
          date: '2026-12-08T09:00:00Z',
          snippet: 'Here are the numbers',
          labels: ['INBOX'],
          unread: false,
          importance: { level: 'normal', reasons: [] },
        },
      ],
      nextPageToken: 'next',
    }
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, page))

    const result = await listMessages(
      { q: 'quarterly report', label: 'INBOX', max: 10, pageToken: 'cursor' },
      { fetchImpl: fetchMock },
    )

    expect(result).toEqual(page)
    expect(fetchMock.mock.calls[0][0]).toBe(
      '/api/gmail/messages?q=quarterly+report&label=INBOX&max=10&pageToken=cursor',
    )
    expect(fetchMock.mock.calls[0][1]?.method).toBe('GET')
  })

  it('leaves empty list parameters out', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(jsonResponse(200, { mode: 'fake', items: [], nextPageToken: null }))

    await listMessages({ q: '', label: null }, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/gmail/messages')
  })

  it('reads one message and one thread by id', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, { mode: 'fake', item: message }))
      .mockResolvedValueOnce(jsonResponse(200, { mode: 'fake', item: { id: 'thr1', messages: [message] } }))

    const loaded = await getMessage('msg1', { fetchImpl: fetchMock })
    const thread = await getThread('thr1', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/gmail/messages/msg1')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/gmail/threads/thr1')
    expect(loaded.item.bodyText).toContain('Hello')
    expect(thread.item.messages).toHaveLength(1)
  })
})

describe('gmailApi AI calls', () => {
  it('summarizes a message and a thread with POST', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, summary))
      .mockResolvedValueOnce(jsonResponse(200, { ...summary, summary: 'Thread summary.' }))

    const messageSummary = await summarizeMessage('msg1', { fetchImpl: fetchMock })
    const threadSummary = await summarizeThread('thr1', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/gmail/messages/msg1/summary')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/gmail/threads/thr1/summary')
    expect(messageSummary.model).toBe('subq-savant-1.4')
    expect(threadSummary.summary).toBe('Thread summary.')
  })

  it('returns the stored summaries of the GETs', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, summary))
      .mockResolvedValueOnce(jsonResponse(200, summary))

    await expect(getMessageSummary('msg1', { fetchImpl: fetchMock })).resolves.toEqual(summary)
    await expect(getThreadSummary('thr1', { fetchImpl: fetchMock })).resolves.toEqual(summary)

    expect(fetchMock.mock.calls[0][0]).toBe('/api/gmail/messages/msg1/summary')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('GET')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/gmail/threads/thr1/summary')
  })

  it('returns null for a 404 of either summary GET', async () => {
    const notFound = () =>
      jsonResponse(404, { title: 'Summary not found.', status: 404, detail: 'No summary yet.' })
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(notFound()))

    await expect(getMessageSummary('msg1', { fetchImpl: fetchMock })).resolves.toBeNull()
    await expect(getThreadSummary('thr1', { fetchImpl: fetchMock })).resolves.toBeNull()
  })

  it('keeps a non-404 failure of a summary GET as an error', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(jsonResponse(503, { title: 'Gmail is unavailable.', status: 503 }))

    const error = (await getMessageSummary('msg1', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(503)
  })

  it('proposes action items and accepts one as a task', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(
        jsonResponse(200, {
          mode: 'fake',
          items: [{ title: 'Review the numbers', dueDate: '2026-12-10', notes: 'From Ada' }],
        }),
      )
      .mockResolvedValueOnce(jsonResponse(201, task))

    const proposals = await proposeActionItems('msg1', { fetchImpl: fetchMock })
    const created = await acceptActionItem(
      { title: 'Review the numbers', dueDate: '2026-12-10', notes: 'From Ada', sourceMessageId: 'msg1' },
      { fetchImpl: fetchMock },
    )

    expect(fetchMock.mock.calls[0][0]).toBe('/api/gmail/messages/msg1/action-items')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(proposals.items[0].title).toBe('Review the numbers')

    const [url, init] = fetchMock.mock.calls[1] as [string, RequestInit]
    expect(url).toBe('/api/gmail/action-items/accept')
    expect(init.method).toBe('POST')
    expect(JSON.parse(String(init.body))).toEqual({
      title: 'Review the numbers',
      dueDate: '2026-12-10',
      notes: 'From Ada',
      sourceMessageId: 'msg1',
    })
    expect(created.id).toBe(task.id)
  })

  it('sends null for an empty due date and notes when accepting', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, task))

    await acceptActionItem({ title: 'Review', sourceMessageId: 'msg1' }, { fetchImpl: fetchMock })

    expect(JSON.parse(String(fetchMock.mock.calls[0][1]?.body))).toEqual({
      title: 'Review',
      dueDate: null,
      notes: null,
      sourceMessageId: 'msg1',
    })
  })

  it('reports every field error of a 400 accept at once', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: {
          title: ['Title is required.'],
          dueDate: ['Due date must be a valid date.'],
          sourceMessageId: ['Source message id is required.'],
        },
      }),
    )

    const error = (await acceptActionItem({ title: '', sourceMessageId: '' }, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.isValidation).toBe(true)
    expect(Object.keys(error.errors).sort()).toEqual(['dueDate', 'sourceMessageId', 'title'])
  })

  it('maps an unreadable AI answer (502) to an ApiError with its fixed title', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(502, {
        title: 'The AI answer could not be read',
        status: 502,
        detail: 'The AI returned an answer this app could not read.',
      }),
    )

    const error = (await proposeActionItems('msg1', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(502)
    expect(error.title).toBe('The AI answer could not be read')
  })

  it('suggests a reply draft with a POST', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, draft))

    const created = await suggestReplyDraft('msg1', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/gmail/messages/msg1/reply-draft')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(created.status).toBe('proposed')
  })
})

describe('gmailApi drafts', () => {
  it('lists drafts with and without a status', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, [draft]))

    await listDrafts(null, { fetchImpl: fetchMock })
    await listDrafts('proposed', { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/gmail/drafts')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/gmail/drafts?status=proposed')
  })

  it('reads and updates one draft', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(200, draft))
      .mockResolvedValueOnce(jsonResponse(200, { ...draft, body: 'Edited.' }))

    await getDraft(draft.id, { fetchImpl: fetchMock })
    const updated = await updateDraft(
      draft.id,
      { to: draft.to, subject: draft.subject, body: 'Edited.' },
      { fetchImpl: fetchMock },
    )

    expect(fetchMock.mock.calls[0][0]).toBe(`/api/gmail/drafts/${draft.id}`)
    const [url, init] = fetchMock.mock.calls[1] as [string, RequestInit]
    expect(url).toBe(`/api/gmail/drafts/${draft.id}`)
    expect(init.method).toBe('PUT')
    expect(JSON.parse(String(init.body))).toEqual({ to: draft.to, subject: draft.subject, body: 'Edited.' })
    expect(updated.body).toBe('Edited.')
  })

  it('reports all field errors of a rejected edit', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        status: 400,
        errors: {
          to: ['Recipient must be one valid email address.'],
          subject: ['Subject is required.'],
          body: ['Body is required.'],
        },
      }),
    )

    const error = (await updateDraft(draft.id, { to: 'x', subject: '', body: '' }, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(Object.keys(error.errors).sort()).toEqual(['body', 'subject', 'to'])
  })

  it('keeps the 409 of an edit of a decided draft', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, { title: 'Draft is not proposed.', status: 409, detail: 'Already approved.' }),
    )

    const error = (await updateDraft(draft.id, { to: 'a@b.c', subject: 's', body: 'b' }, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(409)
    expect(error.title).toBe('Draft is not proposed.')
  })

  it('approves a draft once and keeps the honest answer of the server', async () => {
    const decision = {
      id: draft.id,
      status: 'created',
      gmailDraftId: 'gmail-draft-1',
      errorCode: null,
      message: 'Draft saved in Gmail. It was not sent.',
    }
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, decision))

    const result = await approveDraft(draft.id, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe(`/api/gmail/drafts/${draft.id}/approve`)
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(result).toEqual(decision)
  })

  it('keeps a failed approve as a 200 body with its error code', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(200, {
        id: draft.id,
        status: 'failed',
        gmailDraftId: null,
        errorCode: 'gmail_500',
        message: 'The draft was not created in Gmail.',
      }),
    )

    const result = await approveDraft(draft.id, { fetchImpl: fetchMock })

    expect(result.status).toBe('failed')
    expect(result.gmailDraftId).toBeNull()
    expect(result.errorCode).toBe('gmail_500')
  })

  it('keeps the 409 of a second approve', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'Draft is not proposed.',
        status: 409,
        detail: 'The draft was already approved or rejected.',
      }),
    )

    const error = (await approveDraft(draft.id, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(409)
  })

  it('rejects a draft with a POST', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(200, {
        id: draft.id,
        status: 'rejected',
        gmailDraftId: null,
        errorCode: null,
        message: 'The draft was rejected. Nothing was created in Gmail.',
      }),
    )

    const result = await rejectDraft(draft.id, { fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe(`/api/gmail/drafts/${draft.id}/reject`)
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
    expect(result.status).toBe('rejected')
  })
})
