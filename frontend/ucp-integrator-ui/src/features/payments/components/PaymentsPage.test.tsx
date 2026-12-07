import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import type { PaymentPath, PaymentSettings } from '../api/paymentsApi'
import { PaymentsPage } from './PaymentsPage'

const api = (path: string) => new URL(path, env.VITE_API_URL).toString()

const path = (name: PaymentPath, enabled: boolean, handlerName: string | null = null) => ({
  path: name,
  enabled,
  supportedByConnector: true,
  advertised: enabled && handlerName !== null,
  handlerName,
  handlerId: null,
  requiresMandate: name === 'savedToken',
})

const defaults: PaymentSettings = {
  paths: [
    path('hostedPage', true, 'com.ucpintegration.payment.hosted_page'),
    path('walletToken', false),
    path('cashOnDelivery', true, 'com.ucpintegration.payment.cash_on_delivery'),
    path('savedToken', false),
  ],
  wallet: null,
  savedCard: {
    enabled: false,
    maxPerOrderMinor: 0,
    maxPerDayMinor: 0,
    categories: [],
    liabilityAcceptedAt: null,
    liabilityAcceptedBy: null,
  },
  currency: 'GEL',
  revision: 0,
  updatedAt: null,
}

function gateway({ roles = ['Admin'], settings = defaults }: { roles?: string[]; settings?: PaymentSettings } = {}) {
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
    http.get(api('/admin/payments'), () => HttpResponse.json(settings)),
  )
}

/** The ruled row of one payment path. */
async function row(title: string) {
  const item = (await screen.findByText(title)).closest('li')
  if (!item) throw new Error(`No row for ${title}`)
  return item
}

describe('PaymentsPage', () => {
  it('shows what agents are offered, and offers the wallet once its handler is described', async () => {
    let body: Record<string, unknown> | undefined
    gateway()
    server.use(
      http.put(api('/admin/payments'), async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json({
          ...defaults,
          revision: 1,
          updatedAt: '2026-12-05T10:00:00+00:00',
          paths: defaults.paths.map((p) =>
            p.path === 'walletToken' ? path('walletToken', true, 'com.google.pay') : p,
          ),
        })
      }),
    )
    const user = userEvent.setup()
    await renderWithRouter(PaymentsPage)

    const hosted = await row("Store's payment page")
    expect(within(hosted).getByText('Offered')).toBeInTheDocument()
    const wallet = await row('Wallet')
    expect(within(wallet).getByText('Off')).toBeInTheDocument()

    await user.click(screen.getByRole('checkbox', { name: /Wallet/ }))
    const name = screen.getByLabelText('Handler name')
    expect(name).toHaveValue('com.google.pay')
    await user.clear(screen.getByLabelText('Configuration'))
    await user.type(screen.getByLabelText('Configuration'), '[[1]')
    await user.click(screen.getByRole('button', { name: 'Save payment settings' }))
    expect(await screen.findByText(/must be a JSON object/)).toBeInTheDocument()
    expect(body).toBeUndefined()

    await user.clear(screen.getByLabelText('Configuration'))
    await user.click(screen.getByRole('button', { name: 'Save payment settings' }))

    await waitFor(() => expect(body).toBeDefined())
    expect(body).toMatchObject({
      revision: 0,
      walletEnabled: true,
      wallet: { name: 'com.google.pay', configJson: '{}' },
    })
    expect(await within(await row('Wallet')).findByText('Offered')).toBeInTheDocument()
  })

  it("lets a store take a payment only with the buyer's signed approval", async () => {
    let body: Record<string, unknown> | undefined
    gateway()
    server.use(
      http.put(api('/admin/payments'), async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json({ ...defaults, revision: 1, updatedAt: '2026-12-07T10:00:00+00:00' })
      }),
    )
    const user = userEvent.setup()
    await renderWithRouter(PaymentsPage)

    // Offered for each path that is on, except the saved card, which always needs one.
    const cash = await row('Cash on delivery')
    expect(within(await row('Wallet')).queryByRole('checkbox', { name: /signed approval/ })).not.toBeInTheDocument()
    expect(
      within(await row('Saved card, without the buyer')).queryByRole('checkbox', { name: /signed approval/ }),
    ).not.toBeInTheDocument()

    await user.click(within(cash).getByRole('checkbox', { name: /signed approval/ }))
    await user.click(screen.getByRole('button', { name: 'Save payment settings' }))

    await waitFor(() => expect(body).toBeDefined())
    expect(body).toMatchObject({ mandatePaths: ['cashOnDelivery'] })
  })

  it('switches saved cards on only with limits and the liability accepted', async () => {
    let body: Record<string, unknown> | undefined
    gateway()
    server.use(
      http.put(api('/admin/payments'), async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json({ ...defaults, revision: 1 })
      }),
    )
    const user = userEvent.setup()
    await renderWithRouter(PaymentsPage)

    await user.click(await screen.findByRole('checkbox', { name: /Saved card, without the buyer/ }))
    await user.click(screen.getByRole('button', { name: 'Save payment settings' }))
    expect(screen.getByText('Accept the terms to switch saved cards on.')).toBeInTheDocument()
    expect(screen.getAllByText(/Enter an amount/)).toHaveLength(2)

    await user.type(screen.getByLabelText('Most for one order'), '100')
    await user.type(screen.getByLabelText('Most for one buyer in a day'), '50')
    await user.click(screen.getByRole('checkbox', { name: /I accept these terms/ }))
    await user.click(screen.getByRole('button', { name: 'Save payment settings' }))
    expect(screen.getByText(/at least as large as the per-order limit/)).toBeInTheDocument()

    await user.clear(screen.getByLabelText('Most for one buyer in a day'))
    await user.type(screen.getByLabelText('Most for one buyer in a day'), '300')
    await user.type(screen.getByLabelText('Only these product categories'), 'wine, sweets')
    await user.click(screen.getByRole('button', { name: 'Save payment settings' }))

    await waitFor(() => expect(body).toBeDefined())
    expect(body).toMatchObject({
      savedCard: { enabled: true, maxPerOrderMinor: 10_000, maxPerDayMinor: 30_000, categories: ['wine', 'sweets'] },
      acceptLiability: true,
    })
  })

  it('shows a non-admin the settings without a way to change them', async () => {
    gateway({ roles: ['Viewer'] })
    await renderWithRouter(PaymentsPage)

    expect(await screen.findByText(/Only admins can change how buyers pay/)).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: /Wallet/ })).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Save payment settings' })).not.toBeInTheDocument()
  })
})
