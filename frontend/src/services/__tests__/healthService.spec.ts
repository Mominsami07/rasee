import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { checkHealth, HEALTH_READY_PATH, HEALTH_TIMEOUT_MS } from '../healthService'

function fakeResponse(status: number, body: unknown): Response {
  return {
    status,
    json: async () => body,
  } as unknown as Response
}

describe('checkHealth', () => {
  const fetchMock = vi.fn()

  beforeEach(() => {
    fetchMock.mockReset()
    vi.stubGlobal('fetch', fetchMock)
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    vi.useRealTimers()
  })

  it('requests /health/ready', async () => {
    fetchMock.mockResolvedValue(fakeResponse(200, { status: 'Healthy', checks: [] }))

    await checkHealth()

    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(fetchMock.mock.calls[0][0]).toBe(HEALTH_READY_PATH)
  })

  it('classifies HTTP 200 as healthy and parses the JSON body', async () => {
    const report = {
      status: 'Healthy',
      service: 'PersonalExecutive.Api',
      timestampUtc: '2026-12-08T10:00:00.000Z',
      checks: [{ name: 'postgres', status: 'Healthy', durationMs: 4.1, description: null }],
    }
    fetchMock.mockResolvedValue(fakeResponse(200, report))

    const result = await checkHealth()

    expect(result.state).toBe('healthy')
    expect(result.httpStatus).toBe(200)
    expect(result.state === 'healthy' ? result.report : null).toEqual(report)
  })

  it('classifies HTTP 503 as unhealthy and keeps check descriptions', async () => {
    const report = {
      status: 'Unhealthy',
      checks: [
        {
          name: 'postgres',
          status: 'Unhealthy',
          durationMs: 12.5,
          description: 'connection refused',
        },
      ],
    }
    fetchMock.mockResolvedValue(fakeResponse(503, report))

    const result = await checkHealth()

    expect(result.state).toBe('unhealthy')
    expect(result.httpStatus).toBe(503)
    expect(result.state === 'unhealthy' ? result.report?.checks?.[0]?.description : null).toBe(
      'connection refused',
    )
  })

  it('classifies HTTP 500 as unreachable', async () => {
    fetchMock.mockResolvedValue(fakeResponse(500, { title: 'Server error' }))

    const result = await checkHealth()

    expect(result.state).toBe('unreachable')
    expect(result.state === 'unreachable' ? result.reason : null).toBe('http')
    expect(result.state === 'unreachable' ? result.httpStatus : null).toBe(500)
  })

  it('classifies a network failure as unreachable and does not throw', async () => {
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'))

    const result = await checkHealth()

    expect(result.state).toBe('unreachable')
    expect(result.state === 'unreachable' ? result.reason : null).toBe('network')
    expect(result.state === 'unreachable' ? result.message : '').toContain('Cannot reach API')
  })

  it('aborts after the client timeout and reports a timeout', async () => {
    fetchMock.mockImplementation(
      (_input: RequestInfo | URL, init?: RequestInit) =>
        new Promise<Response>((_resolve, reject) => {
          init?.signal?.addEventListener('abort', () => {
            reject(new DOMException('The operation was aborted.', 'AbortError'))
          })
        }),
    )

    vi.useFakeTimers()
    const pending = checkHealth({ timeoutMs: 50 })
    await vi.advanceTimersByTimeAsync(50)
    const result = await pending

    expect(result.state).toBe('unreachable')
    expect(result.state === 'unreachable' ? result.reason : null).toBe('timeout')
    expect(fetchMock.mock.calls[0][1]?.signal).toBeInstanceOf(AbortSignal)
  })

  it('defaults the timeout to 10 s', () => {
    expect(HEALTH_TIMEOUT_MS).toBe(10_000)
  })

  it('treats a non-JSON body as a null report but keeps the state', async () => {
    fetchMock.mockResolvedValue({
      status: 503,
      json: async () => {
        throw new SyntaxError('Unexpected token')
      },
    } as unknown as Response)

    const result = await checkHealth()

    expect(result.state).toBe('unhealthy')
    expect(result.state === 'unhealthy' ? result.report : 'missing').toBeNull()
  })
})
