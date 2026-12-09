import { describe, expect, it, vi } from 'vitest'
import { ApiError } from '../http'
import { disconnect, getStatus, startConnect, type GoogleStatus } from '../googleApi'

function jsonResponse(status: number, body: unknown): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as unknown as Response
}

const status: GoogleStatus = {
  mode: 'live',
  connected: true,
  status: 'connected',
  accountEmail: 'owner@example.com',
  scopes: ['https://www.googleapis.com/auth/gmail.readonly'],
  reconnectReason: null,
  features: { gmail: true, calendar: true },
}

describe('googleApi', () => {
  it('reads the connection status', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, status))

    const result = await getStatus({ fetchImpl: fetchMock })

    expect(fetchMock.mock.calls[0][0]).toBe('/api/google/status')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('GET')
    expect(result).toEqual(status)
  })

  it('keeps the reconnect reason and the account email of a reconnect', async () => {
    const reconnect: GoogleStatus = {
      ...status,
      connected: false,
      status: 'reconnectNeeded',
      reconnectReason: 'Google no longer accepts the stored authorization.',
    }
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(200, reconnect))

    const result = await getStatus({ fetchImpl: fetchMock })

    expect(result.status).toBe('reconnectNeeded')
    expect(result.reconnectReason).toContain('no longer accepts')
  })

  it('starts the consent flow with a POST and returns the authorization URL', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(jsonResponse(200, { authorizationUrl: 'https://accounts.google.com/o/oauth2/v2/auth?x=1' }))

    const result = await startConnect({ fetchImpl: fetchMock })

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/google/oauth/start')
    expect(init.method).toBe('POST')
    expect(init.body).toBeUndefined()
    expect(result.authorizationUrl).toContain('accounts.google.com')
  })

  it('disconnects with a POST and returns nothing for a 204', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 204,
      json: async () => {
        throw new SyntaxError('No content')
      },
    } as unknown as Response)

    await expect(disconnect({ fetchImpl: fetchMock })).resolves.toBeUndefined()
    expect(fetchMock.mock.calls[0][0]).toBe('/api/google/disconnect')
    expect(fetchMock.mock.calls[0][1]?.method).toBe('POST')
  })

  it('surfaces the 409 of fake mode with its problem details', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(409, {
        title: 'Google is not configured.',
        status: 409,
        detail: 'Google is not configured; the app is using demo data.',
      }),
    )

    const error = (await startConnect({ fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(409)
    expect(error.title).toBe('Google is not configured.')
    expect(error.detail).toContain('demo data')
  })

  it('turns a network failure into an ApiError with status 0', async () => {
    const fetchMock = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'))

    const error = (await getStatus({ fetchImpl: fetchMock }).catch(
      (caught: ApiError) => caught,
    )) as ApiError

    expect(error.status).toBe(0)
    expect(error.isNetwork).toBe(true)
  })
})
