import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { summary, withSummary } from '../test/trafficFixtures'
import { api, page, signedInAs } from '../test/webhookFixtures'
import { http, HttpResponse } from 'msw'
import { MonitoringPage } from './MonitoringPage'

const quietQueue = http.get(api('/admin/webhooks/deliveries'), () => HttpResponse.json(page([], {})))

describe('Traffic dashboard', () => {
  it('reads the window as one totals line, a plot with its table, and a funnel', async () => {
    server.use(signedInAs(['Viewer']), quietQueue, withSummary())

    await renderWithRouter(MonitoringPage)

    const traffic = await screen.findByRole('region', { name: 'Agent calls' })
    const figure = (term: string) => within(traffic).getByText(term, { selector: 'dt' }).parentElement
    expect(figure('Calls')).toHaveTextContent('120')
    expect(figure('p95 time')).toHaveTextContent('840 ms')
    expect(figure('Refused')).toHaveTextContent('6 5.0%')

    // The readout names the latest interval until another is picked; the arrow keys step back through them.
    const plot = within(traffic).getByRole('slider', { name: /Calls per interval/ })
    const readout = document.getElementById(plot.getAttribute('aria-describedby') ?? '')
    expect(readout).toHaveTextContent('80 calls')
    expect(readout).toHaveTextContent('1.2 s')
    plot.focus()
    await userEvent.keyboard('{ArrowLeft}{ArrowLeft}')
    expect(readout).toHaveTextContent('40 calls')

    // Empty intervals stay out of the table view.
    await userEvent.click(within(traffic).getByText('Show the figures as a table'))
    expect(within(traffic).getAllByRole('row')).toHaveLength(3)

    const checkout = screen.getByRole('region', { name: 'Checkouts' })
    expect(within(checkout).getByText('Completed').closest('li')).toHaveTextContent('Completed4 40%')
    expect(within(checkout).getByRole('link', { name: /mandate_amount_exceeded/ })).toHaveAttribute(
      'href',
      '/audit?operation=complete_checkout&outcome=refused&q=mandate_amount_exceeded',
    )
  })

  it('breaks the traffic down by agent and links each row to its calls', async () => {
    server.use(signedInAs(['Viewer']), quietQueue, withSummary())

    await renderWithRouter(MonitoringPage)

    const breakdown = await screen.findByRole('region', { name: 'Where the calls went' })
    expect(within(breakdown).getByRole('link', { name: 'complete_checkout' })).toHaveAttribute(
      'href',
      '/audit?operation=complete_checkout',
    )
    await userEvent.click(within(breakdown).getByRole('button', { name: 'Agent' }))
    expect(within(breakdown).getByRole('link', { name: 'cartwise.ai' })).toHaveAttribute(
      'href',
      `/audit?agent=${encodeURIComponent('https://cartwise.ai/ucp')}`,
    )
  })

  it('stamps a connector operation failing more than one call in ten', async () => {
    server.use(signedInAs(['Viewer']), quietQueue, withSummary())

    await renderWithRouter(MonitoringPage)

    const platform = await screen.findByRole('region', { name: 'Store platform' })
    const rows = within(platform).getAllByRole('listitem')
    expect(rows[0]).toHaveTextContent('checkout.complete')
    expect(rows[0]).toHaveTextContent('Failing')
    expect(rows[1]).toHaveTextContent('Answering')
  })

  it('asks for the window that was picked', async () => {
    const windows: (string | null)[] = []
    server.use(
      signedInAs(['Viewer']),
      quietQueue,
      withSummary(summary(), (w) => windows.push(w)),
    )

    await renderWithRouter(MonitoringPage)

    const switcher = await screen.findByRole('group', { name: 'Time window' })
    expect(within(switcher).getByRole('button', { name: '24 hours' })).toHaveAttribute('aria-pressed', 'true')
    await userEvent.click(within(switcher).getByRole('button', { name: '7 days' }))
    await waitFor(() => expect(windows).toContain('7d'))
  })

  it('says so when no agent has called in the window', async () => {
    const empty = summary({
      totals: { requests: 0, refused: 0, rejected: 0, failed: 0, p50Ms: null, p95Ms: null },
      series: [],
      byOperation: [],
      byTransport: [],
      byAgent: [],
      funnel: { created: 0, ready: 0, attempted: 0, escalated: 0, completed: 0, failed: 0, canceled: 0 },
      mandateRejections: [],
      upstream: [],
    })
    server.use(signedInAs(['Viewer']), quietQueue, withSummary(empty))

    await renderWithRouter(MonitoringPage)

    expect(await screen.findByText('No agent has called the gateway in this window.')).toBeInTheDocument()
    expect(screen.getByText('No checkout was started in this window.')).toBeInTheDocument()
    expect(screen.getByText('The connector made no live calls in this window.')).toBeInTheDocument()
  })
})
