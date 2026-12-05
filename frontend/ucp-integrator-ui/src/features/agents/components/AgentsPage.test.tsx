import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { agentSummary, api, details, signedInAs } from '../test/agentFixtures'
import { AgentsPage } from './AgentsPage'

const waitingAgent = agentSummary({ name: 'New Bot', profileUrl: 'https://newbot.ai/ucp', status: 'pendingApproval' })
const partner = agentSummary({ name: 'Partner', rateLimitPerMinute: 600, activeApiKeys: 2, registeredByAdmin: true })

describe('AgentsPage', () => {
  it('puts the agents waiting at the gate first and approves one in place', async () => {
    let agents = [waitingAgent, partner]
    let decided: string | undefined
    server.use(
      signedInAs(['Admin']),
      http.get(api('/admin/agents'), () => HttpResponse.json(agents)),
      http.post(api(`/admin/agents/${waitingAgent.id}/approve`), () => {
        decided = waitingAgent.id
        const approved = { ...waitingAgent, status: 'allowed' as const, revision: 2 }
        agents = [approved, partner]
        return HttpResponse.json(details(approved))
      }),
    )

    await renderWithRouter(AgentsPage)

    const queue = await screen.findByRole('region', { name: 'Waiting at the gate' })
    expect(
      within(queue).getByText('1 agent is asking to shop here. Its requests are refused until you decide.'),
    ).toBeInTheDocument()
    expect(within(queue).getByText('newbot.ai')).toBeInTheDocument()

    await userEvent.click(await within(queue).findByRole('button', { name: 'Approve New Bot' }))

    await waitFor(() => expect(decided).toBe(waitingAgent.id))
    expect(await within(queue).findByText('No one is waiting.')).toBeInTheDocument()
    expect(screen.getByText('New Bot is allowed. Its next request goes through.')).toBeInTheDocument()
  })

  it('lists the registry with each agent stamped and its own limit', async () => {
    server.use(
      signedInAs(['Admin']),
      http.get(api('/admin/agents'), () => HttpResponse.json([waitingAgent, partner])),
    )

    await renderWithRouter(AgentsPage)

    const registry = await screen.findByRole('region', { name: 'Registry' })
    expect(within(registry).queryByText('New Bot')).not.toBeInTheDocument()
    expect(within(registry).getByText('Allowed')).toBeInTheDocument()
    expect(within(registry).getByText('600 / min')).toBeInTheDocument()
    expect(within(registry).getByRole('link', { name: 'Partner' })).toHaveAttribute('href', `/agents/${partner.id}`)
  })

  it('registers a partner platform and opens its record', async () => {
    let body: unknown
    const created = agentSummary({ name: 'Acme', profileUrl: 'https://acme.example/ucp', registeredByAdmin: true })
    server.use(
      signedInAs(['Integrator']),
      http.get(api('/admin/agents'), () => HttpResponse.json([])),
      http.post(api('/admin/agents'), async ({ request }) => {
        body = await request.json()
        return HttpResponse.json(details(created), { status: 201 })
      }),
    )

    const { router } = await renderWithRouter(AgentsPage)

    await userEvent.click(await screen.findByRole('button', { name: 'Register agent' }))
    await userEvent.type(screen.getByLabelText('Profile URL'), 'not a url')
    await userEvent.click(screen.getByRole('button', { name: 'Register' }))
    expect(screen.getByText("Enter the full https:// address of the agent's profile.")).toBeInTheDocument()

    await userEvent.clear(screen.getByLabelText('Profile URL'))
    await userEvent.type(screen.getByLabelText('Profile URL'), 'https://acme.example/ucp')
    await userEvent.type(screen.getByLabelText('Name (optional)'), 'Acme')
    await userEvent.click(screen.getByRole('button', { name: 'Register' }))

    await waitFor(() => expect(router.state.location.pathname).toBe(`/agents/${created.id}`))
    expect(body).toEqual({ profileUrl: 'https://acme.example/ucp', name: 'Acme' })
  })

  it('lets viewers read the registry but not decide', async () => {
    server.use(
      signedInAs(['Viewer']),
      http.get(api('/admin/agents'), () => HttpResponse.json([waitingAgent])),
    )

    await renderWithRouter(AgentsPage)

    expect(await screen.findByText(/only admins and integrators can approve/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Approve/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Register agent' })).not.toBeInTheDocument()
  })
})
