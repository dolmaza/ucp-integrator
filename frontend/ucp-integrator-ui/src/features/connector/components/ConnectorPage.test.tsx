import { useRouterState } from '@tanstack/react-router'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { connectorSearchSchema } from '../model/search'
import { connector, contracts, runs, templates, versions } from '../test/connectorFixtures'
import { ConnectorPage } from './ConnectorPage'

const api = (path: string) => new URL(path, env.VITE_API_URL).toString()

function Page() {
  const search = useRouterState({ select: (state) => state.location.search })
  return <ConnectorPage search={connectorSearchSchema.parse(search)} />
}

function gateway({
  roles = ['Admin'],
  exists = true,
  secrets = [] as { name: string; updatedAt: string; allowedHosts: string[] }[],
} = {}) {
  const calls: { method: string; path: string; body: unknown }[] = []
  const record = async (request: Request) => {
    const body = request.method === 'GET' ? undefined : await request.json().catch(() => undefined)
    calls.push({ method: request.method, path: new URL(request.url).pathname, body })
  }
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
    http.get(api('/admin/connector'), () =>
      exists
        ? HttpResponse.json(connector)
        : HttpResponse.json({ title: 'No connector', code: 'Connector.NotFound' }, { status: 404 }),
    ),
    http.get(api('/admin/connector/templates'), () => HttpResponse.json(templates)),
    http.get(api('/admin/connector/operations'), () => HttpResponse.json(contracts)),
    http.get(api('/admin/connector/versions/:number'), ({ params }) =>
      HttpResponse.json(versions[Number(params.number) as 1 | 2]),
    ),
    http.get(api('/admin/connector/versions/:number/test-runs'), ({ params }) =>
      HttpResponse.json(Number(params.number) === 2 ? runs : []),
    ),
    http.get(api('/admin/secrets'), () => HttpResponse.json(secrets)),
    http.post(api('/admin/connector'), async ({ request }) => {
      await record(request)
      return HttpResponse.json({ id: connector.id }, { status: 201 })
    }),
    http.put(api('/admin/connector/versions/:number/definition'), async ({ request }) => {
      await record(request)
      return HttpResponse.json({ number: 2, definitionRevision: 4, status: 'draft' })
    }),
    http.put(api('/admin/secrets/:name'), async ({ request }) => {
      await record(request)
      return new HttpResponse(null, { status: 204 })
    }),
  )
  return calls
}

describe('ConnectorPage', () => {
  it('sets up the connector from a template on first run', async () => {
    const calls = gateway({ exists: false })
    await renderWithRouter(Page, { path: '/connector' })

    expect(await screen.findByRole('heading', { name: 'Set up the connector' })).toBeInTheDocument()
    await userEvent.type(screen.getByLabelText('Name'), 'Main shop')
    expect(await screen.findByRole('radio', { name: /Mock shop \(Generic REST\)/ })).toBeChecked()
    await userEvent.click(screen.getByRole('button', { name: 'Create the first draft' }))

    await waitFor(() =>
      expect(calls).toContainEqual({
        method: 'POST',
        path: '/admin/connector',
        body: { name: 'Main shop', templateKey: 'mock-shop' },
      }),
    )
  })

  it('opens the draft with its stage, missing credential and what it can do', async () => {
    gateway()
    await renderWithRouter(Page, { path: '/connector' })

    expect(await screen.findByRole('heading', { level: 1, name: 'Mock shop' })).toBeInTheDocument()
    expect(screen.getByLabelText('Version')).toHaveValue('2')
    expect(screen.getAllByText('Draft').length).toBeGreaterThan(0)
    expect(screen.getByText(/these credentials are stored: mock-shop-api-key/)).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'What v2 can do' })).toBeInTheDocument()
    expect(screen.getByRole('row', { name: /Cart/ })).toHaveTextContent('cart.get')
    expect(screen.getByRole('button', { name: 'Test all operations' })).toBeEnabled()
  })

  it('compares a version with the one it was copied from', async () => {
    gateway()
    await renderWithRouter(Page, { path: '/connector' })

    await userEvent.click(await screen.findByRole('button', { name: 'Compare v1 → v2' }))

    const diff = await screen.findByRole('heading', { name: /v1 → v2: changes 1/ })
    expect(diff.parentElement).toHaveTextContent(
      "$.operations['catalog.search'].response.fields.items.items.fields.title",
    )
  })

  it('maps a field by clicking the value in the sample response, then saves the draft', async () => {
    const calls = gateway()
    await renderWithRouter(Page, { path: '/connector?tab=operations&op=catalog.search' })

    const title = await screen.findByRole('textbox', { name: 'JSONPath for title' })
    await userEvent.click(title)
    await userEvent.click(screen.getByRole('button', { name: 'Map $.data[0].name' }))

    expect(title).toHaveValue('$.name')
    expect(screen.getByText('title now reads $.name.')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true))
    const saved = calls.find((call) => call.method === 'PUT')?.body as {
      definitionRevision: number
      definition: {
        operations: Record<string, { response: { fields: { items: { items: { fields: Record<string, unknown> } } } } }>
      }
    }
    expect(saved.definitionRevision).toBe(3)
    expect(saved.definition.operations['catalog.search']?.response.fields.items.items.fields.title).toEqual({
      path: '$.name',
    })
  })

  it('holds unsaved edits in a bar wherever the engineer is, until saved or reverted', async () => {
    gateway()
    await renderWithRouter(Page, { path: '/connector?tab=operations&op=catalog.search' })

    const title = await screen.findByRole('textbox', { name: 'JSONPath for title' })
    await userEvent.type(title, '$.name')

    const bar = screen.getByRole('region', { name: 'Unsaved changes' })
    expect(bar).toHaveTextContent('Saving writes them to draft v2.')
    expect(screen.getByText('Unsaved')).toBeInTheDocument()
    expect(screen.getAllByRole('link', { name: /catalog\.search.*edited, not saved/ }).length).toBeGreaterThan(0)

    await userEvent.click(within(bar).getByRole('button', { name: 'Revert' }))
    expect(screen.queryByRole('region', { name: 'Unsaved changes' })).not.toBeInTheDocument()
    expect(screen.getByRole('textbox', { name: 'JSONPath for title' })).toHaveValue('')
  })

  it('shows what publishing changes against the live version before it is confirmed', async () => {
    gateway()
    server.use(
      http.get(api('/admin/connector/versions/:number'), ({ params }) =>
        HttpResponse.json(Number(params.number) === 2 ? { ...versions[2], status: 'tested' } : versions[1]),
      ),
    )
    await renderWithRouter(Page, { path: '/connector' })

    await userEvent.click(await screen.findByRole('button', { name: 'Publish' }))

    const confirm = screen.getByRole('group', { name: /Publish v2\?/ })
    expect(await within(confirm).findByText(/Changed lines since live v1: 1\./)).toBeInTheDocument()
    expect(within(confirm).getByText(/Agents keep the same capabilities\./)).toBeInTheDocument()
    expect(within(confirm).getByRole('button', { name: 'Publish now' })).toBeInTheDocument()
  })

  it("shows the operation's last result and what changed since the run before", async () => {
    gateway()
    await renderWithRouter(Page, { path: '/connector?tab=operations&op=catalog.search' })

    const test = await screen.findByRole('region', { name: 'Test against the store' })
    expect(within(test).getByText('Passed')).toBeInTheDocument()
    expect(within(test).getByText('$.items[0].price.amountMinor')).toBeInTheDocument()
    expect(within(test).getByRole('deletion')).toHaveTextContent('3400')
    expect(within(test).getByRole('insertion')).toHaveTextContent('3450')
  })

  it('stores a credential without ever showing it back', async () => {
    const calls = gateway()
    await renderWithRouter(Page, { path: '/connector?tab=connection' })

    expect(await screen.findByLabelText('Name')).toHaveValue('mock-shop-api-key')
    await userEvent.type(screen.getByLabelText('Value'), 'shop-key')
    await userEvent.click(screen.getByRole('button', { name: 'Store credential' }))

    await waitFor(() =>
      expect(calls).toContainEqual({
        method: 'PUT',
        path: '/admin/secrets/mock-shop-api-key',
        body: { value: 'shop-key' },
      }),
    )
    expect(screen.getByLabelText('Value')).toHaveValue('')
  })

  it('lets an admin say which hosts a stored credential may be sent to', async () => {
    const calls = gateway({
      secrets: [{ name: 'mock-shop-api-key', updatedAt: '2026-12-06T10:00:00+00:00', allowedHosts: [] }],
    })
    await renderWithRouter(Page, { path: '/connector?tab=connection' })

    expect(await screen.findByText(/Not bound to a host/)).toBeInTheDocument()
    await userEvent.type(screen.getByLabelText('Allowed hosts'), 'https://shop.example')
    await userEvent.click(screen.getByRole('button', { name: 'Store credential' }))
    expect(await screen.findByText(/List host names only/)).toBeInTheDocument()

    await userEvent.clear(screen.getByLabelText('Allowed hosts'))
    await userEvent.type(screen.getByLabelText('Allowed hosts'), 'shop.example, shop.example:8443')
    await userEvent.click(screen.getByRole('button', { name: 'Store credential' }))

    await waitFor(() =>
      expect(calls).toContainEqual({
        method: 'PUT',
        path: '/admin/secrets/mock-shop-api-key',
        body: { allowedHosts: ['shop.example', 'shop.example:8443'] },
      }),
    )
  })

  it('lets an admin clear the hosts of a stored credential', async () => {
    const calls = gateway({
      secrets: [{ name: 'mock-shop-api-key', updatedAt: '2026-12-06T10:00:00+00:00', allowedHosts: ['shop.example'] }],
    })
    await renderWithRouter(Page, { path: '/connector?tab=connection' })

    await userEvent.click(await screen.findByRole('button', { name: 'Clear hosts' }))
    expect(screen.getByText(/Clear the hosts of mock-shop-api-key/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Clear hosts' }))

    await waitFor(() =>
      expect(calls).toContainEqual({
        method: 'PUT',
        path: '/admin/secrets/mock-shop-api-key',
        body: { allowedHosts: [] },
      }),
    )
  })

  it('shows an integrator where a credential goes but not the field that changes it', async () => {
    gateway({
      roles: ['Integrator'],
      secrets: [{ name: 'mock-shop-api-key', updatedAt: '2026-12-06T10:00:00+00:00', allowedHosts: ['shop.example'] }],
    })
    await renderWithRouter(Page, { path: '/connector?tab=connection' })

    expect(await screen.findByText('shop.example')).toBeInTheDocument()
    expect(screen.getByLabelText('Value')).toBeInTheDocument()
    expect(screen.queryByLabelText('Allowed hosts')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Clear hosts' })).not.toBeInTheDocument()
  })

  it('lets a viewer read everything but change nothing', async () => {
    gateway({ roles: ['Viewer'] })
    await renderWithRouter(Page, { path: '/connector?tab=operations&op=catalog.search' })

    expect(await screen.findByRole('textbox', { name: 'JSONPath for id' })).toHaveAttribute('readonly')
    expect(screen.queryByRole('button', { name: 'Test all operations' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Test this operation' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Map \$/ })).not.toBeInTheDocument()
  })
})
