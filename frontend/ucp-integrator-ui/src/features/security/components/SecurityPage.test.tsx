import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import type { SecurityPolicy, SigningKey } from '../api/securityApi'
import { SecurityPage } from './SecurityPage'

const api = (path: string) => new URL(path, env.VITE_API_URL).toString()

const defaults: SecurityPolicy = {
  requireSignedRequests: true,
  newAgentStatus: 'pendingApproval',
  defaultRateLimitPerMinute: 120,
  dataRetentionDays: 90,
  revision: 0,
  updatedAt: null,
}

const activeKey: SigningKey = {
  keyId: 'VNfBY2bG4hp1Rk_active',
  algorithm: 'ES256',
  curve: 'P-256',
  x: 'x',
  y: 'y',
  status: 'active',
  createdAt: '2026-12-05T08:00:00+00:00',
  retiredAt: null,
  publishedUntil: null,
  revokedAt: null,
}

const retiredKey: SigningKey = {
  ...activeKey,
  keyId: 'Q8rA0pZ_retired',
  status: 'retired',
  retiredAt: '2026-12-05T08:00:00+00:00',
  publishedUntil: '2099-12-12T08:00:00+00:00',
}

function gateway({
  roles = ['Admin'],
  policy = defaults,
  keys = [activeKey],
}: { roles?: string[]; policy?: SecurityPolicy; keys?: SigningKey[] } = {}) {
  server.use(
    http.get(api('/admin/auth/me'), () =>
      HttpResponse.json({
        id: crypto.randomUUID(),
        email: 'admin@local.dev',
        roles,
        mustChangePassword: false,
        twoFactorEnabled: false,
      }),
    ),
    http.get(api('/admin/security-policy'), () => HttpResponse.json(policy)),
    http.get(api('/admin/signing-keys'), () => HttpResponse.json(keys)),
  )
}

describe('SecurityPage', () => {
  it('shows the defaults in force and saves a change', async () => {
    let body: unknown
    gateway()
    server.use(
      http.put(api('/admin/security-policy'), async ({ request }) => {
        body = await request.json()
        return HttpResponse.json({
          ...defaults,
          ...(body as object),
          revision: 1,
          updatedAt: '2026-12-05T10:00:00+00:00',
        })
      }),
    )

    await renderWithRouter(SecurityPage)

    const rules = await screen.findByRole('region', { name: 'Entry rules' })
    expect(within(rules).getByText('Defaults')).toBeInTheDocument()
    expect(within(rules).getByRole('radio', { name: /Signed requests only/ })).toBeChecked()
    expect(within(rules).getByRole('radio', { name: /Waits for approval/ })).toBeChecked()
    expect(within(rules).getByRole('button', { name: 'Save rules' })).toBeDisabled()

    await userEvent.click(within(rules).getByRole('radio', { name: /Is allowed at once/ }))
    await userEvent.clear(within(rules).getByLabelText('Keep finished sessions for'))
    await userEvent.type(within(rules).getByLabelText('Keep finished sessions for'), '30')
    await userEvent.click(within(rules).getByRole('button', { name: 'Save rules' }))

    await waitFor(() =>
      expect(body).toEqual({
        revision: 0,
        requireSignedRequests: true,
        newAgentStatus: 'allowed',
        defaultRateLimitPerMinute: 120,
        dataRetentionDays: 30,
      }),
    )
    // Saving remounts the sheet on the new revision.
    expect(await screen.findByText(/^Saved /)).toBeInTheDocument()
  })

  it('refuses an out-of-range retention before sending it', async () => {
    gateway()

    await renderWithRouter(SecurityPage)

    const retention = await screen.findByLabelText('Keep finished sessions for')
    await userEvent.clear(retention)
    await userEvent.type(retention, '9999')
    await userEvent.click(screen.getByRole('button', { name: 'Save rules' }))

    expect(screen.getByText('Enter a whole number of days from 1 to 3650.')).toBeInTheDocument()
  })

  it('offers to load the newer rules when someone else saved first', async () => {
    gateway()
    server.use(
      http.put(api('/admin/security-policy'), () =>
        HttpResponse.json({ title: 'Stale', code: 'SecurityPolicy.StaleRevision' }, { status: 409 }),
      ),
    )

    await renderWithRouter(SecurityPage)

    await userEvent.click(await screen.findByRole('radio', { name: /Also accept unsigned requests/ }))
    await userEvent.click(screen.getByRole('button', { name: 'Save rules' }))

    expect(await screen.findByRole('button', { name: 'Load the latest rules' })).toBeInTheDocument()
  })

  it('rotates the signing key after asking, and withdraws a retiring one', async () => {
    let rotated = false
    let revoked: string | undefined
    gateway({ keys: [activeKey, retiredKey] })
    server.use(
      http.post(api('/admin/signing-keys/rotate'), () => {
        rotated = true
        return HttpResponse.json({ ...activeKey, keyId: 'new-key' })
      }),
      http.post(api(`/admin/signing-keys/${retiredKey.keyId}/revoke`), () => {
        revoked = retiredKey.keyId
        return new HttpResponse(null, { status: 204 })
      }),
    )

    await renderWithRouter(SecurityPage)

    const keys = await screen.findByRole('region', { name: 'Signing keys' })
    expect(within(keys).getByText('Active')).toBeInTheDocument()
    expect(within(keys).getByText('Retiring')).toBeInTheDocument()
    expect(within(keys).getAllByRole('button', { name: 'Withdraw now' })).toHaveLength(1)

    await userEvent.click(within(keys).getByRole('button', { name: 'Rotate key' }))
    await userEvent.click(within(keys).getByRole('button', { name: 'Rotate' }))
    await waitFor(() => expect(rotated).toBe(true))
    expect(await within(keys).findByText('New active key new-key.')).toBeInTheDocument()

    await userEvent.click(within(keys).getByRole('button', { name: 'Withdraw now' }))
    const question = within(keys).getByRole('group', { name: /Withdraw this key from the profile now/ })
    await userEvent.click(within(question).getByRole('button', { name: 'Withdraw now' }))
    await waitFor(() => expect(revoked).toBe(retiredKey.keyId))
  })

  it('shows integrators the rules and keys without the controls', async () => {
    gateway({ roles: ['Integrator'] })

    await renderWithRouter(SecurityPage)

    expect(
      await screen.findByText('Only admins can change the security policy or the signing keys.'),
    ).toBeInTheDocument()
    expect(await screen.findByText('Active')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save rules' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Rotate key' })).not.toBeInTheDocument()
    expect(screen.getByRole('radio', { name: /Signed requests only/ })).toBeDisabled()
  })
})
