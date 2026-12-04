import type { z } from 'zod'
import { env } from '@/shared/config/env'
import { useSessionStore } from '@/shared/session/sessionStore'
import { ApiError } from './apiError'
import { refreshSessionResponse } from './generated/contract.zod'

export { ApiError, isApiError } from './apiError'

const refreshPath = '/admin/auth/refresh'

async function send(path: string, init: RequestInit): Promise<Response> {
  try {
    // The refresh cookie is scoped to /admin/auth and only travels with credentials included.
    return await fetch(new URL(path, env.VITE_API_URL), { credentials: 'include', ...init })
  } catch (cause) {
    throw ApiError.network(cause)
  }
}

/** Raw request without session handling, for anonymous probes. */
export async function http(path: string, init?: RequestInit): Promise<Response> {
  const response = await send(path, init ?? {})
  if (!response.ok) throw await ApiError.fromResponse(response)
  return response
}

let inFlightRefresh: Promise<boolean> | null = null

/**
 * Rotates the refresh cookie for a new access token. Concurrent callers share one request:
 * a second rotation with the already-consumed cookie would trip the server's reuse detection
 * and revoke the whole session.
 */
export function refreshAccessToken(): Promise<boolean> {
  inFlightRefresh ??= (async () => {
    try {
      const response = await send(refreshPath, { method: 'POST' })
      if (!response.ok) {
        useSessionStore.getState().end()
        return false
      }
      const session = refreshSessionResponse.parse(await response.json())
      useSessionStore.getState().start(session.accessToken, session.accessTokenExpiresAt)
      return true
    } finally {
      inFlightRefresh = null
    }
  })()
  return inFlightRefresh
}

type RequestOptions<TSchema extends z.ZodType> = {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  body?: unknown
  schema?: TSchema
  signal?: AbortSignal
  /** Sends no bearer token and never refreshes: for endpoints whose own 401 is an answer (sign-in). */
  anonymous?: boolean
}

function withAuth(options: RequestOptions<z.ZodType>): RequestInit {
  const token = options.anonymous ? null : useSessionStore.getState().accessToken
  const headers = new Headers({ Accept: 'application/json' })
  if (options.body !== undefined) headers.set('Content-Type', 'application/json')
  if (token) headers.set('Authorization', `Bearer ${token}`)
  return {
    method: options.method ?? 'GET',
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
    signal: options.signal,
  }
}

/** Authenticated JSON request: on 401 it refreshes once and retries; the response is parsed with the schema. */
export async function apiRequest<TSchema extends z.ZodType = z.ZodVoid>(
  path: string,
  options: RequestOptions<TSchema> = {},
): Promise<z.infer<TSchema>> {
  let response = await send(path, withAuth(options))

  if (response.status === 401 && !options.anonymous && (await refreshAccessToken())) {
    response = await send(path, withAuth(options))
  }

  if (!response.ok) throw await ApiError.fromResponse(response)
  if (!options.schema || response.status === 204) return undefined as z.infer<TSchema>
  return options.schema.parse(await response.json())
}
