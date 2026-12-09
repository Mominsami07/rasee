/**
 * Small shared HTTP helper for the JSON API modules (`tasksApi`, `categoriesApi`).
 *
 * Every failure becomes a typed `ApiError`: a non-2xx answer carries the HTTP status, the
 * ProblemDetails title/detail and the field errors of a 400 (`errors: { field: [messages] }`),
 * while a failed request (network, malformed JSON) is reported with `status: 0`. Views never see
 * a raw `TypeError` or a `SyntaxError` from `fetch`.
 */

/** Field errors of a 400: camelCase field name (or `body`) -> messages. */
export type FieldErrors = Record<string, string[]>

export class ApiError extends Error {
  /** HTTP status, or 0 when the request never got an answer. */
  readonly status: number
  readonly title: string | null
  readonly detail: string | null
  readonly errors: FieldErrors
  /** The stable problem code (the `code` extension, e.g. `calendar_permission_missing`), if any. */
  readonly code: string | null
  /** The problem type URI, if any. */
  readonly type: string | null
  /**
   * The ProblemDetails extensions beyond the known fields (for example the `proposalId` of a
   * 409 `block_already_proposed`). Kept as data: a view reads them by name, never trusts them.
   */
  readonly extensions: Record<string, unknown>

  constructor(
    message: string,
    options: {
      status: number
      title?: string | null
      detail?: string | null
      errors?: FieldErrors
      code?: string | null
      type?: string | null
      extensions?: Record<string, unknown>
    },
  ) {
    super(message)
    this.name = 'ApiError'
    this.status = options.status
    this.title = options.title ?? null
    this.detail = options.detail ?? null
    this.errors = options.errors ?? {}
    this.code = options.code ?? null
    this.type = options.type ?? null
    this.extensions = options.extensions ?? {}
  }

  /** One extension value as a non-empty string, or null (an id is the only shape used). */
  extension(name: string): string | null {
    const value = this.extensions[name]
    return typeof value === 'string' && value !== '' ? value : null
  }

  get isNotFound(): boolean {
    return this.status === 404
  }

  get isValidation(): boolean {
    return this.status === 400
  }

  get isNetwork(): boolean {
    return this.status === 0
  }

  /** True when the request failed without the server validating the input (network or 5xx). */
  get isRetryable(): boolean {
    return this.status === 0 || this.status >= 500
  }
}

export interface ApiRequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  /** Sent as JSON when defined. */
  body?: unknown
  /** Query string parameters; undefined, null and empty values are left out. */
  query?: Record<string, string | number | boolean | null | undefined>
  signal?: AbortSignal
  /** Injectable fetch, mainly for tests. Defaults to the global fetch. */
  fetchImpl?: typeof fetch
}

const API_BASE = '/api'

/** Builds `/api/path?a=1&b=2`, skipping empty values. */
export function buildUrl(
  path: string,
  query?: Record<string, string | number | boolean | null | undefined>,
): string {
  const url = `${API_BASE}${path.startsWith('/') ? path : `/${path}`}`
  if (!query) {
    return url
  }

  const params = new URLSearchParams()
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null || value === '') {
      continue
    }
    params.append(key, String(value))
  }

  const queryString = params.toString()
  return queryString ? `${url}?${queryString}` : url
}

interface ProblemDetailsBody {
  title?: unknown
  detail?: unknown
  status?: unknown
  errors?: unknown
  type?: unknown
  code?: unknown
  [extension: string]: unknown
}

/** The ProblemDetails members with a meaning of their own; everything else is an extension. */
const KNOWN_PROBLEM_FIELDS = new Set(['type', 'title', 'status', 'detail', 'instance', 'errors', 'code'])

/** Keeps the extensions of a problem body (e.g. `proposalId`) so a typed error can carry them. */
function readExtensions(problem: ProblemDetailsBody | null): Record<string, unknown> {
  if (problem === null) {
    return {}
  }
  const extensions: Record<string, unknown> = {}
  for (const [key, value] of Object.entries(problem)) {
    if (!KNOWN_PROBLEM_FIELDS.has(key)) {
      extensions[key] = value
    }
  }
  return extensions
}

/** Keeps only `{ field: string[] }` entries so a strange body cannot break the view. */
function readFieldErrors(raw: unknown): FieldErrors {
  if (raw === null || typeof raw !== 'object') {
    return {}
  }

  const errors: FieldErrors = {}
  for (const [field, messages] of Object.entries(raw as Record<string, unknown>)) {
    if (Array.isArray(messages)) {
      errors[field] = messages.map((message) => String(message))
    } else if (typeof messages === 'string') {
      errors[field] = [messages]
    }
  }
  return errors
}

async function readProblem(response: Response): Promise<ProblemDetailsBody | null> {
  try {
    const body: unknown = await response.json()
    return body !== null && typeof body === 'object' ? (body as ProblemDetailsBody) : null
  } catch {
    // A non-JSON error body (proxy error page, empty 500) must not hide the status.
    return null
  }
}

function statusMessage(status: number): string {
  if (status === 404) return 'Not found.'
  if (status === 400) return 'The request was rejected.'
  if (status >= 500) return 'The server failed to handle the request.'
  return `The request failed with HTTP ${status}.`
}

/**
 * Performs one JSON request and returns the parsed body (or `undefined` for an empty 2xx body).
 * Throws `ApiError` on any failure.
 */
export async function requestJson<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
  const fetchImpl: typeof fetch = options.fetchImpl ?? ((input, init) => globalThis.fetch(input, init))
  const url = buildUrl(path, options.query)

  const headers: Record<string, string> = { Accept: 'application/json' }
  const init: RequestInit = { method: options.method ?? 'GET', headers, signal: options.signal }
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json'
    init.body = JSON.stringify(options.body)
  }

  let response: Response
  try {
    response = await fetchImpl(url, init)
  } catch {
    throw new ApiError('Cannot reach the API: the request failed.', { status: 0 })
  }

  if (!response.ok) {
    const problem = await readProblem(response)
    const title = typeof problem?.title === 'string' ? problem.title : null
    const detail = typeof problem?.detail === 'string' ? problem.detail : null
    throw new ApiError(detail ?? title ?? statusMessage(response.status), {
      status: response.status,
      title,
      detail,
      errors: readFieldErrors(problem?.errors),
      code: typeof problem?.code === 'string' ? problem.code : null,
      type: typeof problem?.type === 'string' ? problem.type : null,
      extensions: readExtensions(problem),
    })
  }

  if (response.status === 204) {
    return undefined as T
  }

  try {
    return (await response.json()) as T
  } catch {
    throw new ApiError('The API returned a response that is not valid JSON.', {
      status: response.status,
    })
  }
}
