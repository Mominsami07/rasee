import { describe, expect, it, vi } from 'vitest'
import { ApiError, buildUrl, requestJson } from '../http'
import {
  changeTaskStatus,
  createTask,
  deleteTask,
  listTasks,
  toQueryParams,
  DEFAULT_TASK_QUERY,
  type Task,
  type TaskInput,
} from '../tasksApi'
import {
  createCategory,
  deleteCategory,
  listCategories,
  updateCategory,
} from '../categoriesApi'

function jsonResponse(status: number, body: unknown): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as unknown as Response
}

const task: Task = {
  id: '11111111-1111-1111-1111-111111111111',
  title: 'Write the report',
  description: null,
  status: 'inProgress',
  priority: 'high',
  dueDate: '2026-12-08',
  categoryId: null,
  categoryName: null,
  createdAtUtc: '2026-12-01T10:00:00Z',
  updatedAtUtc: '2026-12-02T10:00:00Z',
  completedAtUtc: null,
  isOverdue: false,
}

const taskInput: TaskInput = {
  title: 'Write the report',
  description: null,
  status: 'todo',
  priority: 'medium',
  dueDate: null,
  categoryId: null,
}

describe('buildUrl', () => {
  it('prefixes /api and appends the non-empty query parameters', () => {
    expect(buildUrl('/tasks', { status: 'todo', page: 2, search: '', empty: undefined })).toBe(
      '/api/tasks?status=todo&page=2',
    )
  })

  it('keeps the path alone when there is no query', () => {
    expect(buildUrl('categories')).toBe('/api/categories')
  })
})

describe('requestJson', () => {
  it('returns the parsed body of a 2xx answer', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, { value: 42 }))

    const result = await requestJson<{ value: number }>('/x', { fetchImpl: fetchMock })

    expect(result).toEqual({ value: 42 })
    expect(fetchMock.mock.calls[0][0]).toBe('/api/x')
  })

  it('sends a JSON body with the right headers', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(201, task))

    await createTask(taskInput, { fetchImpl: fetchMock })

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/tasks')
    expect(init.method).toBe('POST')
    expect((init.headers as Record<string, string>)['Content-Type']).toBe('application/json')
    expect(JSON.parse(String(init.body))).toEqual(taskInput)
  })

  it('turns a 400 problem details into an ApiError with the field errors', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { title: ['Title is required.'], dueDate: ['Due date must be a valid date.'] },
      }),
    )

    const promise = createTask(taskInput, { fetchImpl: fetchMock })

    await expect(promise).rejects.toBeInstanceOf(ApiError)
    await promise.catch((error: ApiError) => {
      expect(error.status).toBe(400)
      expect(error.isValidation).toBe(true)
      expect(error.errors.title).toEqual(['Title is required.'])
      expect(error.errors.dueDate).toEqual(['Due date must be a valid date.'])
    })
  })

  it('keeps a body error of a 400', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(
        jsonResponse(400, { status: 400, errors: { body: ['Request body must be valid JSON.'] } }),
      )

    const error = (await requestJson('/tasks', {
      method: 'POST',
      body: {},
      fetchImpl: fetchMock,
    }).catch((caught: ApiError) => caught)) as ApiError

    expect(error.status).toBe(400)
    expect(error.errors.body).toEqual(['Request body must be valid JSON.'])
  })

  it('turns a 404 into an ApiError flagged as not found', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(
        jsonResponse(404, { title: 'Task not found.', status: 404, detail: 'No task exists.' }),
      )

    const error = (await requestJson('/tasks/missing', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(404)
    expect(error.isNotFound).toBe(true)
    expect(error.title).toBe('Task not found.')
  })

  it('turns a network failure into an ApiError with status 0', async () => {
    const fetchMock = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'))

    const error = (await requestJson('/tasks', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(0)
    expect(error.isNetwork).toBe(true)
    expect(error.isRetryable).toBe(true)
    expect(error.message).toContain('Cannot reach the API')
  })

  it('handles a 404 without a JSON body', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: false,
      status: 404,
      json: async () => {
        throw new SyntaxError('Unexpected end of JSON input')
      },
    } as unknown as Response)

    const error = (await requestJson('/tasks/x', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(404)
    expect(error.errors).toEqual({})
  })

  it('ignores a malformed errors object instead of throwing', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(jsonResponse(400, { status: 400, errors: { title: 'not an array' } }))

    const error = (await requestJson('/tasks', { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(400)
    expect(error.errors.title).toEqual(['not an array'])
  })

  it('returns undefined for a 204 answer', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 204,
      json: async () => {
        throw new SyntaxError('No content')
      },
    } as unknown as Response)

    await expect(deleteTask(task.id, { fetchImpl: fetchMock })).resolves.toBeUndefined()
    expect(fetchMock.mock.calls[0][1]?.method).toBe('DELETE')
  })
})

describe('tasksApi', () => {
  it('builds the list query string from the filters', () => {
    expect(
      toQueryParams({
        statuses: ['todo', 'inProgress'],
        priorities: ['urgent'],
        categoryId: 'abc',
        overdueOnly: true,
        search: '  report ',
        sortBy: 'title',
        sortDir: 'desc',
        page: 3,
        pageSize: 10,
      }),
    ).toEqual({
      status: 'todo,inProgress',
      priority: 'urgent',
      categoryId: 'abc',
      overdue: true,
      search: 'report',
      sortBy: 'title',
      sortDir: 'desc',
      page: 3,
      pageSize: 10,
    })
  })

  it('omits empty filters and keeps sort and paging defaults', () => {
    expect(toQueryParams(DEFAULT_TASK_QUERY)).toEqual({
      sortBy: 'dueDate',
      sortDir: 'asc',
      page: 1,
      pageSize: 20,
    })
  })

  it('lists tasks and returns the page', async () => {
    const page = { items: [task], page: 1, pageSize: 20, totalCount: 1 }
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, page))

    const result = await listTasks({ ...DEFAULT_TASK_QUERY, statuses: ['todo'] }, { fetchImpl: fetchMock })

    expect(result).toEqual(page)
    expect(fetchMock.mock.calls[0][0]).toBe('/api/tasks?status=todo&sortBy=dueDate&sortDir=asc&page=1&pageSize=20')
  })

  it('changes a status with PATCH and a status body', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, task))

    await changeTaskStatus(task.id, 'done', { fetchImpl: fetchMock })

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe(`/api/tasks/${task.id}/status`)
    expect(init.method).toBe('PATCH')
    expect(JSON.parse(String(init.body))).toEqual({ status: 'done' })
  })
})

describe('categoriesApi', () => {
  const category = {
    id: '22222222-2222-2222-2222-222222222222',
    name: 'Work',
    color: '#1A2B3C',
    createdAtUtc: '2026-12-01T10:00:00Z',
  }

  it('lists categories', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, [category]))
    await expect(listCategories({ fetchImpl: fetchMock })).resolves.toEqual([category])
    expect(fetchMock.mock.calls[0][0]).toBe('/api/categories')
  })

  it('creates, updates and deletes a category', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(201, category))
      .mockResolvedValueOnce(jsonResponse(200, { ...category, name: 'Home' }))
      .mockResolvedValueOnce(jsonResponse(204, null))

    await createCategory({ name: 'Work', color: '#1A2B3C' }, { fetchImpl: fetchMock })
    const updated = await updateCategory(category.id, { name: 'Home', color: null }, { fetchImpl: fetchMock })
    await deleteCategory(category.id, { fetchImpl: fetchMock })

    expect(updated.name).toBe('Home')
    expect(fetchMock.mock.calls[1][0]).toBe(`/api/categories/${category.id}`)
    expect(fetchMock.mock.calls[1][1]?.method).toBe('PUT')
    expect(fetchMock.mock.calls[2][1]?.method).toBe('DELETE')
  })

  it('reports the duplicate-name field error of a 400', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(
        jsonResponse(400, {
          status: 400,
          errors: { name: ['A category with this name already exists.'] },
        }),
      )

    const error = (await createCategory({ name: 'Work', color: null }, { fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.isValidation).toBe(true)
    expect(error.errors.name).toEqual(['A category with this name already exists.'])
  })
})
