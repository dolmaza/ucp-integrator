import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { withSummary } from '../test/trafficFixtures'
import { api, deadLetter, delivery, page, signedInAs } from '../test/webhookFixtures'
import { MonitoringPage } from './MonitoringPage'

const lost = deadLetter({ orderRef: '1042', orderRevision: 2 })
const sent = delivery({ orderRef: '1043' })
const counts = { pending: 0, delivered: 1, dead_lettered: 1 }

describe('MonitoringPage', () => {
  beforeEach(() => server.use(withSummary()))

  it('puts the dead letters first and replays one in place', async () => {
    let dead = [lost]
    let replayed: string | undefined
    server.use(
      signedInAs(['Integrator']),
      http.get(api('/admin/webhooks/deliveries'), ({ request }) => {
        const status = new URL(request.url).searchParams.get('status')
        return HttpResponse.json(status === 'dead_lettered' ? page(dead, counts) : page([...dead, sent], counts))
      }),
      http.post(api(`/admin/webhooks/deliveries/${lost.id}/replay`), () => {
        replayed = lost.id
        dead = []
        return HttpResponse.json({ ...lost, status: 'pending', attempts: 0 })
      }),
    )

    await renderWithRouter(MonitoringPage)

    const sheet = await screen.findByRole('region', { name: 'Dead letters' })
    expect(within(sheet).getByText(/1 event ran out of retries/)).toBeInTheDocument()
    expect(within(sheet).getByRole('link', { name: 'Order 1042 · update 2' })).toHaveAttribute(
      'href',
      `/monitoring/webhooks/${lost.id}`,
    )
    expect(within(sheet).getByText(/Gave up after 11 attempts/)).toBeInTheDocument()
    expect(within(sheet).getByText(/last answer HTTP 500/)).toBeInTheDocument()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Replay the event for order 1042' }))

    await waitFor(() => expect(replayed).toBe(lost.id))
    expect(
      await within(sheet).findByText('Every event reached its agent or is still being retried.'),
    ).toBeInTheDocument()
    expect(screen.getByText(/The event for order 1042 is back in the queue/)).toBeInTheDocument()
  })

  it('filters the ledger by status with each count beside it', async () => {
    const asked: (string | null)[] = []
    server.use(
      signedInAs(['Admin']),
      http.get(api('/admin/webhooks/deliveries'), ({ request }) => {
        const status = new URL(request.url).searchParams.get('status')
        asked.push(status)
        if (status === 'dead_lettered') return HttpResponse.json(page([lost], counts))
        if (status === 'delivered') return HttpResponse.json(page([sent], counts))
        return HttpResponse.json(page([lost, sent], counts))
      }),
    )

    await renderWithRouter(MonitoringPage)

    const ledger = await screen.findByRole('region', { name: 'Deliveries' })
    expect(await within(ledger).findByRole('button', { name: 'All 2' })).toHaveAttribute('aria-pressed', 'true')
    expect(within(ledger).getAllByText('Dead letter')).toHaveLength(1)

    await userEvent.click(within(ledger).getByRole('button', { name: 'Delivered 1' }))

    await waitFor(() => expect(within(ledger).queryByText('Dead letter')).not.toBeInTheDocument())
    expect(within(ledger).getByText('Delivered', { selector: 'span.caps' })).toBeInTheDocument()
    expect(asked).toContain('delivered')
  })

  it('lets viewers read the queue without replaying', async () => {
    server.use(
      signedInAs(['Viewer']),
      http.get(api('/admin/webhooks/deliveries'), () => HttpResponse.json(page([lost], counts))),
    )

    await renderWithRouter(MonitoringPage)

    const sheet = await screen.findByRole('region', { name: 'Dead letters' })
    expect(within(sheet).queryByRole('button', { name: /Replay/ })).not.toBeInTheDocument()
    expect(screen.getByText(/Replaying an event needs an admin or integrator/)).toBeInTheDocument()
  })

  it('says so when there is nothing yet', async () => {
    server.use(
      signedInAs(['Admin']),
      http.get(api('/admin/webhooks/deliveries'), () => HttpResponse.json(page([], {}))),
    )

    await renderWithRouter(MonitoringPage)

    expect(await screen.findByText(/No order events yet/)).toBeInTheDocument()
  })
})
