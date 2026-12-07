import { screen, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { OverviewPage } from './OverviewPage'

const healthUrl = new URL('/health', env.VITE_API_URL).toString()
const connectorUrl = new URL('/admin/connector', env.VITE_API_URL).toString()

const alertsUrl = new URL('/admin/monitoring/alerts', env.VITE_API_URL).toString()
const quiet = { alerts: [], windowMinutes: 15, checkedAt: '2026-12-05T10:00:00+00:00' }

const noConnector = http.get(connectorUrl, () =>
  HttpResponse.json({ title: 'No connector', code: 'Connector.NotFound' }, { status: 404 }),
)

describe('OverviewPage', () => {
  beforeEach(() => server.use(http.get(alertsUrl, () => HttpResponse.json(quiet))))

  it('stamps the gateway online when the readiness check is healthy', async () => {
    server.use(
      http.get(healthUrl, () => HttpResponse.text('Healthy')),
      noConnector,
    )

    await renderWithRouter(OverviewPage)

    expect(screen.getByRole('heading', { name: 'Overview' })).toBeInTheDocument()
    expect(await screen.findByText('Online')).toBeInTheDocument()
    expect(screen.getByText(/database reachable/)).toBeInTheDocument()
  })

  it('stamps the gateway unreachable when the readiness check fails', async () => {
    server.use(
      http.get(healthUrl, () => new HttpResponse('Unhealthy', { status: 503 })),
      noConnector,
    )

    await renderWithRouter(OverviewPage)

    expect(await screen.findByText('Unreachable')).toBeInTheDocument()
  })

  it('shows nothing connected yet and the path to the first agent order', async () => {
    server.use(
      http.get(healthUrl, () => HttpResponse.text('Healthy')),
      noConnector,
    )

    await renderWithRouter(OverviewPage)

    expect(await screen.findByText('Not connected')).toBeInTheDocument()
    expect(screen.getByRole('table')).toHaveTextContent('Connect the store platform')
    expect(screen.getAllByRole('row')).toHaveLength(8)
    expect(screen.getAllByRole('link', { name: 'Open Connector' })).toHaveLength(3)
    expect(screen.getByRole('link', { name: 'Open Agents' })).toHaveAttribute('href', '/agents')
    expect(screen.getByRole('link', { name: 'Open Settings' })).toHaveAttribute('href', '/settings')
    expect(screen.getByRole('link', { name: 'Open Fulfillment' })).toHaveAttribute('href', '/fulfillment')
  })

  it('shows the live connector version once one is published', async () => {
    server.use(
      http.get(healthUrl, () => HttpResponse.text('Healthy')),
      http.get(connectorUrl, () =>
        HttpResponse.json({
          id: '01a242e0-1d91-785d-82e9-c43edacc4b6d',
          name: 'Mock shop',
          activeVersion: 3,
          openDraftVersion: null,
          createdAt: '2026-12-05T09:00:00+00:00',
          versions: [],
          activeManifest: {
            ports: [],
            paymentPaths: [],
            unsupportedPaymentPaths: [],
            missingRequiredOperations: [],
            isComplete: true,
          },
        }),
      ),
    )

    await renderWithRouter(OverviewPage)

    expect(await screen.findByText('v3 live')).toBeInTheDocument()
    expect(screen.getByText('Connected')).toBeInTheDocument()
    expect(screen.getByText('Agents reach it through Mock shop.')).toBeInTheDocument()
  })

  it('lists what needs attention, most serious first, with where to follow it up', async () => {
    server.use(
      http.get(healthUrl, () => HttpResponse.text('Healthy')),
      noConnector,
      http.get(alertsUrl, () =>
        HttpResponse.json({
          ...quiet,
          alerts: [
            { code: 'gateway_errors', severity: 'critical', value: 0.125, threshold: 0.05 },
            { code: 'dead_letters', severity: 'warning', value: 3, threshold: 0 },
          ],
        }),
      ),
    )

    await renderWithRouter(OverviewPage)

    const sheet = screen.getByRole('region', { name: 'Needs attention' })
    const [errors, letters] = await within(sheet).findAllByRole('listitem')
    expect(errors).toHaveTextContent('Agent calls are failing')
    expect(errors).toHaveTextContent('12.5% of calls failed with a gateway error, above 5%.')
    expect(errors).toHaveTextContent('Critical')
    expect(within(sheet).getByRole('link', { name: 'See the failed calls' })).toHaveAttribute(
      'href',
      '/audit?outcome=failed',
    )
    expect(letters).toHaveTextContent('3 order events ran out of retries.')
    expect(letters).toHaveTextContent('Warning')
  })

  it('warns for as long as the security policy lets unsigned requests in', async () => {
    server.use(
      http.get(healthUrl, () => HttpResponse.text('Healthy')),
      noConnector,
      http.get(alertsUrl, () =>
        HttpResponse.json({
          ...quiet,
          alerts: [{ code: 'unsigned_requests', severity: 'warning', value: 0, threshold: 0 }],
        }),
      ),
    )

    await renderWithRouter(OverviewPage)

    const sheet = screen.getByRole('region', { name: 'Needs attention' })
    const [unsigned] = await within(sheet).findAllByRole('listitem')
    expect(unsigned).toHaveTextContent('Unsigned requests are allowed')
    expect(unsigned).toHaveTextContent('Warning')
    expect(within(sheet).getByRole('link', { name: 'Open the security policy' })).toHaveAttribute('href', '/security')
  })

  it('stamps the quarter hour clear when nothing needs attention', async () => {
    server.use(
      http.get(healthUrl, () => HttpResponse.text('Healthy')),
      noConnector,
    )

    await renderWithRouter(OverviewPage)

    const sheet = screen.getByRole('region', { name: 'Needs attention' })
    expect(await within(sheet).findByText('Clear')).toBeInTheDocument()
    expect(sheet).toHaveTextContent('Judged on the last 15 minutes')
  })
})
