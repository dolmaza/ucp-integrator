import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { api, deadLetter, delivery, signedInAs } from '../test/webhookFixtures'
import { DeliveryPage } from './DeliveryPage'

const render = (id: string) => renderWithRouter(() => <DeliveryPage deliveryId={id} />)

describe('DeliveryPage', () => {
  it('shows the last attempt of a dead letter and replays it', async () => {
    const lost = deadLetter({ orderRef: '1042', orderRevision: 3 })
    let current = lost
    server.use(
      signedInAs(['Admin']),
      http.get(api(`/admin/webhooks/deliveries/${lost.id}`), () => HttpResponse.json(current)),
      http.post(api(`/admin/webhooks/deliveries/${lost.id}/replay`), () => {
        current = { ...lost, status: 'pending', attempts: 0, nextAttemptAt: '2026-12-05T10:00:00+00:00' }
        return HttpResponse.json(current)
      }),
    )

    await render(lost.id)

    expect(await screen.findByRole('heading', { name: 'Order 1042 · update 3' })).toBeInTheDocument()
    expect(screen.getByText('Dead letter')).toBeInTheDocument()
    expect(screen.getByText('The endpoint answered HTTP 500.')).toBeInTheDocument()
    expect(screen.getByText('None: the retries ran out')).toBeInTheDocument()
    expect(screen.getByText(lost.id)).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Replay' }))

    expect(await screen.findByText('Pending')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Replay' })).not.toBeInTheDocument())
  })

  it('offers no replay for a delivered event', async () => {
    const sent = delivery({ orderRef: '1043' })
    server.use(
      signedInAs(['Admin']),
      http.get(api(`/admin/webhooks/deliveries/${sent.id}`), () => HttpResponse.json(sent)),
    )

    await render(sent.id)

    expect(
      await screen.findByText('The agent’s endpoint acknowledged this event.'.replace('’', "'")),
    ).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Replay' })).not.toBeInTheDocument()
  })

  it('explains a delivery that no longer exists', async () => {
    const id = crypto.randomUUID()
    server.use(
      signedInAs(['Admin']),
      http.get(api(`/admin/webhooks/deliveries/${id}`), () =>
        HttpResponse.json({ title: 'Not found', status: 404, code: 'Webhook.NotFound' }, { status: 404 }),
      ),
    )

    await render(id)

    expect(await screen.findByText(/This delivery no longer exists/)).toBeInTheDocument()
  })
})
