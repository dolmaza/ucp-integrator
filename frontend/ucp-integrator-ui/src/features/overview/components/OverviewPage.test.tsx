import { screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { renderWithProviders } from '@/shared/test/renderWithProviders'
import { server } from '@/shared/test/server'
import { OverviewPage } from './OverviewPage'

const aliveUrl = new URL('/alive', env.VITE_API_URL).toString()

describe('OverviewPage', () => {
  it('reports the API as reachable when the liveness probe is healthy', async () => {
    server.use(http.get(aliveUrl, () => HttpResponse.text('Healthy')))

    renderWithProviders(<OverviewPage />)

    expect(screen.getByRole('heading', { name: 'UCP Integrator' })).toBeInTheDocument()
    expect(await screen.findByText('API: reachable')).toBeInTheDocument()
  })

  it('reports the API as unreachable when the liveness probe fails', async () => {
    server.use(http.get(aliveUrl, () => new HttpResponse(null, { status: 503 })))

    renderWithProviders(<OverviewPage />)

    expect(await screen.findByText('API: unreachable')).toBeInTheDocument()
  })
})
