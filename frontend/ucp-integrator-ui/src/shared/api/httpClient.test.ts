import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { z } from 'zod'
import { env } from '@/shared/config/env'
import { onSessionLost } from '@/shared/session/sessionEvents'
import { useSessionStore } from '@/shared/session/sessionStore'
import { server } from '@/shared/test/server'
import { apiRequest, isApiError, refreshAccessToken } from './httpClient'

const url = (path: string) => new URL(path, env.VITE_API_URL).toString()
const refreshed = {
  accessToken: 'fresh',
  accessTokenExpiresAt: '2026-12-04T12:15:00+00:00',
  profile: {
    id: '0b7c1f9e-3c1a-4d2e-9f00-2a1b3c4d5e6f',
    email: 'admin@local.dev',
    roles: ['Admin'],
    mustChangePassword: false,
    twoFactorEnabled: false,
  },
}

afterEach(() => {
  useSessionStore.getState().end()
  vi.unstubAllGlobals()
})

describe('refreshAccessToken', () => {
  it('shares one rotation between concurrent callers', async () => {
    let calls = 0
    server.use(
      http.post(url('/admin/auth/refresh'), async () => {
        calls += 1
        await new Promise((resolve) => setTimeout(resolve, 20))
        return HttpResponse.json(refreshed)
      }),
    )

    const results = await Promise.all([refreshAccessToken(), refreshAccessToken(), refreshAccessToken()])

    expect(results).toEqual([true, true, true])
    expect(calls).toBe(1)
    expect(useSessionStore.getState().accessToken).toBe('fresh')
  })

  it('takes the browser-wide lock so tabs never rotate the same cookie at once', async () => {
    const request = vi.fn((_name: string, rotate: () => Promise<unknown>) => rotate())
    vi.stubGlobal('navigator', { ...navigator, locks: { request } })
    server.use(http.post(url('/admin/auth/refresh'), () => HttpResponse.json(refreshed)))

    expect(await refreshAccessToken()).toBe(true)
    expect(request).toHaveBeenCalledWith('ucp-admin.refresh-session', expect.any(Function))
  })

  it('ends the session when the cookie is rejected', async () => {
    useSessionStore.getState().start('stale', '2026-12-04T12:00:00+00:00')
    server.use(http.post(url('/admin/auth/refresh'), () => new HttpResponse(null, { status: 401 })))

    expect(await refreshAccessToken()).toBe(false)
    expect(useSessionStore.getState().accessToken).toBeNull()
  })
})

describe('apiRequest', () => {
  it('refreshes once on 401 and retries with the new token', async () => {
    useSessionStore.getState().start('expired', '2026-12-04T12:00:00+00:00')
    server.use(
      http.post(url('/admin/auth/refresh'), () => HttpResponse.json(refreshed)),
      http.get(url('/thing'), ({ request }) =>
        request.headers.get('Authorization') === 'Bearer fresh'
          ? HttpResponse.json({ ok: true })
          : new HttpResponse(null, { status: 401 }),
      ),
    )

    await expect(apiRequest('/thing', { schema: z.object({ ok: z.boolean() }) })).resolves.toEqual({ ok: true })
  })

  it('does not refresh for anonymous calls whose 401 is the answer', async () => {
    let refreshes = 0
    server.use(
      http.post(url('/admin/auth/refresh'), () => {
        refreshes += 1
        return HttpResponse.json(refreshed)
      }),
      http.post(url('/admin/auth/login'), () =>
        HttpResponse.json({ title: 'Invalid credentials', code: 'Auth.InvalidCredentials' }, { status: 401 }),
      ),
    )

    const error = await apiRequest('/admin/auth/login', { method: 'POST', body: {}, anonymous: true }).catch(
      (e: unknown) => e,
    )

    expect(isApiError(error, 401)).toBe(true)
    expect(refreshes).toBe(0)
  })

  it('reports a lost session when a mutation cannot renew it', async () => {
    useSessionStore.getState().start('expired', '2026-12-04T12:00:00+00:00')
    const lost = vi.fn()
    const unsubscribe = onSessionLost(lost)
    server.use(
      http.post(url('/admin/auth/refresh'), () => new HttpResponse(null, { status: 401 })),
      http.post(url('/admin/auth/change-password'), () => new HttpResponse(null, { status: 401 })),
    )

    const error = await apiRequest('/admin/auth/change-password', { method: 'POST', body: {} }).catch((e: unknown) => e)
    unsubscribe()

    expect(isApiError(error, 401)).toBe(true)
    expect(lost).toHaveBeenCalledOnce()
    expect(useSessionStore.getState().accessToken).toBeNull()
  })

  it('does not report a lost session when there was none to lose', async () => {
    const lost = vi.fn()
    const unsubscribe = onSessionLost(lost)
    server.use(
      http.post(url('/admin/auth/refresh'), () => new HttpResponse(null, { status: 401 })),
      http.get(url('/admin/auth/me'), () => new HttpResponse(null, { status: 401 })),
    )

    await apiRequest('/admin/auth/me').catch(() => undefined)
    unsubscribe()

    expect(lost).not.toHaveBeenCalled()
  })
})
