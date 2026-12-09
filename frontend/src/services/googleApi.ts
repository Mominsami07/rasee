/**
 * Typed client for the shared Google connection
 * (`backend/src/PersonalExecutive.Api/Modules/Google/GoogleEndpoints.cs`).
 *
 * The DTOs mirror `GoogleDtos.cs`: camelCase JSON, `status` a camelCase string
 * (`connected`, `reconnectNeeded`, `notConnected`) and `mode` `fake` or `live`.
 * Every function throws `ApiError` on failure (see `http.ts`).
 */

import { requestJson, type ApiRequestOptions } from './http'

/** `GoogleStatusResponse.Mode`: `fake` means no client id (demo data), `live` a real connection. */
export type GoogleMode = 'fake' | 'live'

/** `GoogleStatusResponse.Status` (`GoogleStatusValues`). */
export type GoogleConnectionStatus = 'connected' | 'reconnectNeeded' | 'notConnected'

/** Which features the stored granted scopes allow (D-012; both true in fake mode). */
export interface GoogleFeatures {
  gmail: boolean
  calendar: boolean
}

/** `GET /api/google/status`. `reconnectReason` is plain words, never a raw Google response. */
export interface GoogleStatus {
  mode: GoogleMode
  connected: boolean
  status: GoogleConnectionStatus
  accountEmail: string | null
  scopes: string[]
  reconnectReason: string | null
  features: GoogleFeatures
}

/** `POST /api/google/oauth/start`: the consent URL the browser must open. */
export interface GoogleStart {
  authorizationUrl: string
}

export type GoogleApiOptions = Pick<ApiRequestOptions, 'fetchImpl' | 'signal'>

export async function getStatus(options: GoogleApiOptions = {}): Promise<GoogleStatus> {
  return requestJson<GoogleStatus>('/google/status', options)
}

/** Starts the consent flow; the caller opens `authorizationUrl` (409 in fake mode). */
export async function startConnect(options: GoogleApiOptions = {}): Promise<GoogleStart> {
  return requestJson<GoogleStart>('/google/oauth/start', { method: 'POST', ...options })
}

/** Revokes the stored token (best effort) and deletes the connection; answers 204. */
export async function disconnect(options: GoogleApiOptions = {}): Promise<void> {
  await requestJson<void>('/google/disconnect', { method: 'POST', ...options })
}
