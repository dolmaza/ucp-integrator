import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import type { AgentDetails } from '../api/agentsApi'
import { agentSummary, api, details, signedInAs } from '../test/agentFixtures'
import { AgentPage } from './AgentPage'

const agent = agentSummary({ name: 'Partner', registeredByAdmin: true, lastAuthMethod: 'apiKey' })
const key = {
  id: crypto.randomUUID(),
  prefix: 'a1b2c3d4e5f6',
  label: 'checkout service',
  createdAt: '2026-12-05T08:00:00+00:00',
  revokedAt: null,
}

function gateway(record: AgentDetails, roles = ['Admin']) {
  server.use(
    signedInAs(roles),
    http.get(api(`/admin/agents/${agent.id}`), () => HttpResponse.json(record)),
  )
}

const renderAgent = () => renderWithRouter(() => <AgentPage agentId={agent.id} />)

describe('AgentPage', () => {
  it('shows the record with how the agent last authenticated', async () => {
    gateway(details(agent, [key]))

    await renderAgent()

    expect(await screen.findByRole('heading', { level: 1, name: 'Partner' })).toBeInTheDocument()
    expect(screen.getByText('Registered by an admin', { exact: false })).toBeInTheDocument()
    expect(screen.getByText('API key')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'All agents' })).toHaveAttribute('href', '/agents')
  })

  it('saves a rate limit, and a blank field follows the policy default', async () => {
    let body: unknown
    gateway(details(agent))
    server.use(
      http.put(api(`/admin/agents/${agent.id}`), async ({ request }) => {
        body = await request.json()
        return HttpResponse.json(details({ ...agent, rateLimitPerMinute: 30, revision: 2 }))
      }),
    )

    await renderAgent()

    const limit = await screen.findByLabelText('Rate limit')
    await userEvent.type(limit, '0')
    await userEvent.click(screen.getByRole('button', { name: 'Save record' }))
    expect(screen.getByText('Enter a whole number from 1 to 100000, or leave it blank.')).toBeInTheDocument()

    await userEvent.clear(limit)
    await userEvent.type(limit, '30')
    await userEvent.click(screen.getByRole('button', { name: 'Save record' }))

    await waitFor(() => expect(body).toEqual({ revision: 1, name: 'Partner', rateLimitPerMinute: 30 }))
  })

  it('shows a new key once, on the slip, and never again after it is put away', async () => {
    const issuedKey = { ...key, id: crypto.randomUUID(), label: 'pos' }
    gateway(details(agent))
    server.use(
      http.post(api(`/admin/agents/${agent.id}/api-keys`), () =>
        HttpResponse.json({ key: issuedKey, secret: 'ucpk_a1b2c3d4e5f6_c2VjcmV0' }, { status: 201 }),
      ),
    )
    const writeText = vi.fn().mockResolvedValue(undefined)
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true })

    await renderAgent()

    await userEvent.type(await screen.findByLabelText('Label'), 'pos')
    await userEvent.click(screen.getByRole('button', { name: 'Issue key' }))

    const secret = await screen.findByLabelText('API key secret')
    expect(secret).toHaveTextContent('ucpk_a1b2c3d4e5f6_c2VjcmV0')
    expect(screen.getByRole('heading', { name: 'Your new key: pos' })).toHaveFocus()
    await userEvent.click(screen.getByRole('button', { name: 'Copy key' }))
    expect(writeText).toHaveBeenCalledWith('ucpk_a1b2c3d4e5f6_c2VjcmV0')
    expect(screen.getByRole('button', { name: 'Copied' })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'I stored it' }))
    expect(screen.queryByText('ucpk_a1b2c3d4e5f6_c2VjcmV0')).not.toBeInTheDocument()
  })

  it('revokes a key after asking in place', async () => {
    let revoked = false
    gateway(details(agent, [key]))
    server.use(
      http.delete(api(`/admin/agents/${agent.id}/api-keys/${key.id}`), () => {
        revoked = true
        return HttpResponse.json(details(agent, [{ ...key, revokedAt: '2026-12-05T09:00:00+00:00' }]))
      }),
    )

    await renderAgent()

    const keys = await screen.findByRole('region', { name: 'API keys' })
    await userEvent.click(within(keys).getByRole('button', { name: 'Revoke' }))
    const question = within(keys).getByRole('group', {
      name: 'Revoke checkout service? Requests using it are refused at once.',
    })
    await userEvent.click(within(question).getByRole('button', { name: 'Revoke' }))

    await waitFor(() => expect(revoked).toBe(true))
    expect(await within(keys).findByText('Revoked')).toBeInTheDocument()
  })

  it('denies an allowed agent only after confirming', async () => {
    let denied = false
    gateway(details(agent))
    server.use(
      http.post(api(`/admin/agents/${agent.id}/deny`), () => {
        denied = true
        return HttpResponse.json(details({ ...agent, status: 'denied', revision: 2 }))
      }),
    )

    await renderAgent()

    await userEvent.click(await screen.findByRole('button', { name: 'Deny' }))
    expect(denied).toBe(false)
    const question = screen.getByRole('group', { name: 'Deny Partner? Its requests are refused at once.' })
    await userEvent.click(within(question).getByRole('button', { name: 'Deny' }))

    await waitFor(() => expect(denied).toBe(true))
    expect(await screen.findByText('Denied')).toBeInTheDocument()
  })
})
