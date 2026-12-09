/**
 * Client for the API health endpoint.
 *
 * Classification (see docs/ARCHITECTURE.md):
 * - HTTP 200 -> healthy (JSON body parsed)
 * - HTTP 503 -> unhealthy (JSON body parsed, check descriptions kept)
 * - any other HTTP status, a network failure or the client timeout -> unreachable
 *
 * `checkHealth` never throws: the view always gets a typed result.
 */

export interface HealthCheckEntry {
  name: string
  status: string
  durationMs?: number
  description?: string | null
}

export interface HealthReport {
  status: string
  service?: string
  timestampUtc?: string
  checks?: HealthCheckEntry[]
}

export type HealthState = 'healthy' | 'unhealthy' | 'unreachable'

export type UnreachableReason = 'network' | 'timeout' | 'http'

export interface HealthyResult {
  state: 'healthy'
  httpStatus: 200
  report: HealthReport | null
}

export interface UnhealthyResult {
  state: 'unhealthy'
  httpStatus: 503
  report: HealthReport | null
}

export interface UnreachableResult {
  state: 'unreachable'
  reason: UnreachableReason
  httpStatus?: number
  message: string
}

export type HealthResult = HealthyResult | UnhealthyResult | UnreachableResult

export const HEALTH_READY_PATH = '/health/ready'

/** Client-side timeout for the health request. */
export const HEALTH_TIMEOUT_MS = 10_000

export interface CheckHealthOptions {
  /** Injectable fetch, mainly for tests. Defaults to the global fetch. */
  fetchImpl?: typeof fetch
  timeoutMs?: number
}

async function readReport(response: Response): Promise<HealthReport | null> {
  try {
    const body: unknown = await response.json()
    if (body !== null && typeof body === 'object') {
      return body as HealthReport
    }
    return null
  } catch {
    // A non-JSON or empty body must not break the status page.
    return null
  }
}

export async function checkHealth(options: CheckHealthOptions = {}): Promise<HealthResult> {
  const fetchImpl: typeof fetch =
    options.fetchImpl ?? ((input, init) => globalThis.fetch(input, init))
  const timeoutMs = options.timeoutMs ?? HEALTH_TIMEOUT_MS

  const controller = new AbortController()
  let timedOut = false
  const timer = setTimeout(() => {
    timedOut = true
    controller.abort()
  }, timeoutMs)

  try {
    const response = await fetchImpl(HEALTH_READY_PATH, {
      method: 'GET',
      headers: { Accept: 'application/json' },
      signal: controller.signal,
    })

    if (response.status === 200) {
      return { state: 'healthy', httpStatus: 200, report: await readReport(response) }
    }

    if (response.status === 503) {
      return { state: 'unhealthy', httpStatus: 503, report: await readReport(response) }
    }

    return {
      state: 'unreachable',
      reason: 'http',
      httpStatus: response.status,
      message: `The API answered with HTTP ${response.status}.`,
    }
  } catch {
    if (timedOut) {
      return {
        state: 'unreachable',
        reason: 'timeout',
        message: `The API did not answer within ${timeoutMs / 1000} s.`,
      }
    }
    return {
      state: 'unreachable',
      reason: 'network',
      message: 'Cannot reach API: the request failed.',
    }
  } finally {
    clearTimeout(timer)
  }
}
