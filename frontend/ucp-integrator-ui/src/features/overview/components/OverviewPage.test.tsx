import { screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { renderWithProviders } from '@/shared/test/renderWithProviders'
import { server } from '@/shared/test/server'
import { OverviewPage } from './OverviewPage'

const healthUrl = new URL('/health', env.VITE_API_URL).toString()

describe('OverviewPage', () => {
  it('stamps the gateway online when the readiness check is healthy', async () => {
    server.use(http.get(healthUrl, () => HttpResponse.text('Healthy')))

    renderWithProviders(<OverviewPage />)

    expect(screen.getByRole('heading', { name: 'Overview' })).toBeInTheDocument()
    expect(await screen.findByText('Online')).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('database reachable')
  })

  it('stamps the gateway unreachable when the readiness check fails', async () => {
    server.use(http.get(healthUrl, () => new HttpResponse('Unhealthy', { status: 503 })))

    renderWithProviders(<OverviewPage />)

    expect(await screen.findByText('Unreachable')).toBeInTheDocument()
  })

  it('shows nothing connected yet and the path to the first agent order', () => {
    server.use(http.get(healthUrl, () => HttpResponse.text('Healthy')))

    renderWithProviders(<OverviewPage />)

    expect(screen.getByText('Not connected')).toBeInTheDocument()
    expect(screen.getByRole('table')).toHaveTextContent('Connect the store platform')
    expect(screen.getAllByRole('row')).toHaveLength(6)
  })
})
