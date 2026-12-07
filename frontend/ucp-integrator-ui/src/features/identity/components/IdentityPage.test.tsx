import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import type { IdentityLink, IdentitySettings, OAuthClient } from '../api/identityApi'
import { IdentityPage } from './IdentityPage'

const api = (path: string) => new URL(path, env.VITE_API_URL).toString()

const off: IdentitySettings = {
  enabled: false,
  smsSender: null,
  emailSender: null,
  maxSmsPerHour: 200,
  allowedCountryCodes: ['995'],
  otp: {
    codeLength: 6,
    codeLifetimeSeconds: 300,
    maxCodeAttempts: 5,
    resendCooldownSeconds: 60,
    maxCodesPerPhonePerHour: 5,
  },
  tokens: { accessTokenLifetimeMinutes: 60, refreshTokenLifetimeDays: 90 },
  notifySavedCardCharges: true,
  status: {
    active: false,
    smsReady: false,
    emailReady: false,
    connectorReady: true,
    savedAddresses: true,
    savedCards: false,
    issuer: null,
  },
  scopes: ['dev.ucp.shopping.checkout:manage'],
  revision: 0,
  updatedAt: null,
}

const on: IdentitySettings = {
  ...off,
  enabled: true,
  smsSender: 'TestShop',
  emailSender: 'no-reply@shop.ge',
  status: { ...off.status, active: true, smsReady: true, emailReady: true, issuer: 'https://agents.shop.test' },
  revision: 3,
  updatedAt: '2026-12-05T10:00:00+00:00',
}

const client: OAuthClient = {
  id: '0193f1a4-7c2e-7d4b-9a51-1c2d3e4f5a6b',
  name: 'Gemini Shopping',
  agentId: '0193f1a4-0000-7000-8000-000000000001',
  agentName: 'Gemini',
  agentProfileUrl: 'https://agent.test/profile.json',
  redirectUris: ['https://agent.test/oauth/callback'],
  confidential: true,
  createdAt: '2026-12-05T09:00:00+00:00',
  disabledAt: null,
  revision: 1,
  activeLinks: 1,
}

const link: IdentityLink = {
  id: '0193f1a4-1111-7000-8000-000000000002',
  clientId: client.id,
  clientName: client.name,
  agentName: 'Gemini',
  customerRef: '501',
  maskedPhone: '+995 ••• ••• •56',
  scopes: ['dev.ucp.shopping.checkout:manage'],
  linkedAt: '2026-12-05T09:30:00+00:00',
  lastUsedAt: null,
  revokedAt: null,
  revokedReason: null,
}

function gateway({
  roles = ['Admin'],
  settings = on,
  clients = [client],
  links = [link],
}: { roles?: string[]; settings?: IdentitySettings; clients?: OAuthClient[]; links?: IdentityLink[] } = {}) {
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
    http.get(api('/admin/identity-linking'), () => HttpResponse.json(settings)),
    http.get(api('/admin/identity-linking/clients'), () => HttpResponse.json(clients)),
    http.get(api('/admin/identity-linking/links'), () => HttpResponse.json(links)),
  )
}

describe('IdentityPage', () => {
  it('says what is missing before linking is offered', async () => {
    gateway({ settings: off, clients: [], links: [] })

    await renderWithRouter(IdentityPage)

    const readiness = await screen.findByRole('region', { name: 'Readiness' })
    expect(within(readiness).getByText('Not offered')).toBeInTheDocument()
    const [, , emailSender, sms, connector] = within(readiness).getAllByRole('listitem')
    expect(within(readiness).getAllByRole('listitem')).toHaveLength(5)
    expect(emailSender).toHaveTextContent('Set the address confirmation emails are sent from.')
    expect(sms).toHaveTextContent('Store the Brevo API key under SMS.')
    expect(connector).toHaveTextContent('Ready')
    expect(await screen.findByText('No agent has a client yet.')).toBeInTheDocument()
  })

  it('needs a sender before switching linking on, then saves', async () => {
    let body: Record<string, unknown> | undefined
    gateway({ settings: off })
    server.use(
      http.put(api('/admin/identity-linking'), async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json({ ...on, revision: 1 })
      }),
    )
    const user = userEvent.setup()
    await renderWithRouter(IdentityPage)

    const sheet = await screen.findByRole('region', { name: 'Sign-in' })
    await user.click(within(sheet).getByRole('radio', { name: /Offered to agents/ }))
    await user.click(within(sheet).getByRole('button', { name: 'Save sign-in' }))
    expect(within(sheet).getByText('Set a sender before switching linking on.')).toBeInTheDocument()
    expect(body).toBeUndefined()

    await user.type(within(sheet).getByLabelText('SMS sender'), 'TestShop')
    await user.click(within(sheet).getByRole('button', { name: 'Save sign-in' }))
    expect(within(sheet).getByText('Set an email sender before switching linking on.')).toBeInTheDocument()
    expect(body).toBeUndefined()

    await user.type(within(sheet).getByLabelText('Email sender'), 'Shop <no-reply@shop.ge>')
    await user.click(within(sheet).getByRole('button', { name: 'Save sign-in' }))
    expect(within(sheet).getByText('Enter one email address, for example no-reply@yourstore.ge.')).toBeInTheDocument()
    expect(body).toBeUndefined()

    await user.clear(within(sheet).getByLabelText('Email sender'))
    await user.type(within(sheet).getByLabelText('Email sender'), 'no-reply@shop.ge')
    await user.click(within(sheet).getByRole('button', { name: 'Save sign-in' }))
    await waitFor(() =>
      expect(body).toMatchObject({
        revision: 0,
        enabled: true,
        smsSender: 'TestShop',
        emailSender: 'no-reply@shop.ge',
        maxSmsPerHour: 200,
        allowedCountryCodes: ['995'],
      }),
    )
  })

  it('limits what sign-in texts may cost: an hourly total and the countries texted', async () => {
    let body: Record<string, unknown> | undefined
    gateway({ settings: on })
    server.use(
      http.put(api('/admin/identity-linking'), async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json({ ...on, revision: 2 })
      }),
    )
    const user = userEvent.setup()
    await renderWithRouter(IdentityPage)

    const sheet = await screen.findByRole('region', { name: 'Sign-in' })
    const countries = within(sheet).getByLabelText('Countries codes are texted to')
    expect(countries).toHaveValue('995')
    await user.clear(countries)
    await user.type(countries, 'Georgia')
    await user.click(within(sheet).getByRole('button', { name: 'Save sign-in' }))
    expect(within(sheet).getByText(/Enter 1 to 20 calling codes/)).toBeInTheDocument()
    expect(body).toBeUndefined()

    await user.clear(countries)
    await user.type(countries, '995, +49')
    const perHour = within(sheet).getByLabelText('Sign-in texts an hour, in all')
    await user.clear(perHour)
    await user.type(perHour, '500')
    await user.click(within(sheet).getByRole('button', { name: 'Save sign-in' }))
    await waitFor(() => expect(body).toMatchObject({ maxSmsPerHour: 500, allowedCountryCodes: ['995', '49'] }))
  })

  it('registers a client for an approved agent and shows its secret once', async () => {
    let body: Record<string, unknown> | undefined
    gateway({ clients: [] })
    server.use(
      http.get(api('/admin/agents'), () =>
        HttpResponse.json([
          {
            id: client.agentId,
            name: 'Gemini',
            profileUrl: client.agentProfileUrl,
            status: 'allowed',
            registeredByAdmin: false,
            rateLimitPerMinute: null,
            activeApiKeys: 0,
            createdAt: '2026-12-05T08:00:00+00:00',
            statusChangedAt: '2026-12-05T08:00:00+00:00',
            lastSeenAt: null,
            lastAuthMethod: null,
            revision: 1,
          },
        ]),
      ),
      http.post(api('/admin/identity-linking/clients'), async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json({ client, secret: 'ucpcs_s3cr3t' }, { status: 201 })
      }),
    )
    const user = userEvent.setup()
    await renderWithRouter(IdentityPage)

    const sheet = await screen.findByRole('region', { name: 'Agent clients' })
    await user.click(within(sheet).getByRole('button', { name: 'Register a client' }))
    await user.selectOptions(await within(sheet).findByLabelText('Agent'), 'Gemini')
    await user.type(within(sheet).getByLabelText('Name shoppers see'), 'Gemini Shopping')
    await user.type(within(sheet).getByLabelText('Redirect URIs'), 'https://agent.test/oauth/callback')
    await user.click(within(sheet).getByRole('button', { name: 'Register client' }))

    await waitFor(() =>
      expect(body).toEqual({
        agentId: client.agentId,
        name: 'Gemini Shopping',
        redirectUris: ['https://agent.test/oauth/callback'],
        confidential: true,
      }),
    )
    expect(await within(sheet).findByText('ucpcs_s3cr3t')).toBeInTheDocument()
    expect(within(sheet).getAllByText('0193f1a47c2e7d4b9a511c2d3e4f5a6b').length).toBeGreaterThan(0)
    await user.click(within(sheet).getByRole('button', { name: 'I have stored it' }))
    expect(within(sheet).queryByText('ucpcs_s3cr3t')).not.toBeInTheDocument()
  })

  it('lists linked shoppers masked and unlinks one after confirming', async () => {
    let revoked = ''
    gateway()
    server.use(
      http.post(api('/admin/identity-linking/links/:id/revoke'), ({ params }) => {
        revoked = String(params.id)
        return new HttpResponse(null, { status: 204 })
      }),
    )
    const user = userEvent.setup()
    await renderWithRouter(IdentityPage)

    const sheet = await screen.findByRole('region', { name: 'Linked shoppers' })
    expect(await within(sheet).findByText('+995 ••• ••• •56')).toBeInTheDocument()
    await user.click(within(sheet).getByRole('button', { name: 'Unlink' }))
    expect(revoked).toBe('')
    await user.click(
      within(within(sheet).getByRole('group', { name: /Unlink \+995/ })).getByRole('button', { name: 'Unlink' }),
    )
    await waitFor(() => expect(revoked).toBe(link.id))
  })

  it('lets everyone else read but not change', async () => {
    gateway({ roles: ['Viewer'] })

    await renderWithRouter(IdentityPage)

    expect(await screen.findByText(/Only an Admin can change it/)).toBeInTheDocument()
    expect(await screen.findByText('+995 ••• ••• •56')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save sign-in' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Register a client' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Unlink' })).not.toBeInTheDocument()
  })
})
