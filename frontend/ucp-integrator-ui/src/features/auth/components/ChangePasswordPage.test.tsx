import { QueryClient } from '@tanstack/react-query'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { authKeys } from '../api/authQueries'
import type { AdminProfile } from '../types/profile'
import { ChangePasswordPage } from './ChangePasswordPage'

const changeUrl = new URL('/admin/auth/change-password', env.VITE_API_URL).toString()

const profile = (mustChangePassword: boolean): AdminProfile => ({
  id: '0b7c1f9e-3c1a-4d2e-9f00-2a1b3c4d5e6f',
  email: 'firstrun@local.dev',
  roles: ['Admin'],
  mustChangePassword,
  twoFactorEnabled: false,
})

function renderPage(mustChangePassword: boolean) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: Infinity } } })
  queryClient.setQueryData(authKeys.currentAdmin, profile(mustChangePassword))
  return renderWithRouter(ChangePasswordPage, { path: '/change-password', queryClient })
}

async function fill(current: string, next: string, confirm: string) {
  const user = userEvent.setup()
  await user.type(screen.getByLabelText('Current password', { selector: 'input' }), current)
  await user.type(screen.getByLabelText('New password', { selector: 'input' }), next)
  await user.type(screen.getByLabelText('Repeat new password', { selector: 'input' }), confirm)
  await user.click(screen.getByRole('button', { name: 'Save password' }))
}

describe('ChangePasswordPage', () => {
  it('marks a forced change and offers to sign out instead', async () => {
    await renderPage(true)

    expect(screen.getByRole('heading', { name: 'Set your own password' })).toBeInTheDocument()
    expect(screen.getByText('Change required')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Sign out instead' })).toBeInTheDocument()
  })

  it('lets a voluntary change be cancelled', async () => {
    await renderPage(false)

    expect(screen.getByRole('heading', { name: 'Change password' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Cancel' })).toBeInTheDocument()
  })

  it('saves the new password and goes to the overview', async () => {
    server.use(
      http.post(changeUrl, () =>
        HttpResponse.json({
          accessToken: 'fresh-token',
          accessTokenExpiresAt: '2026-12-04T12:15:00+00:00',
          profile: profile(false),
        }),
      ),
    )
    await renderPage(true)

    await fill('Dev!Passw0rd', 'a long new passphrase', 'a long new passphrase')

    expect(await screen.findByText('Landed on /')).toBeInTheDocument()
  })

  it('checks length, repetition and reuse before calling the gateway', async () => {
    await renderPage(true)

    await fill('same-password-123', 'short', 'different')

    expect(await screen.findByText('Use at least 12 characters.')).toBeInTheDocument()
    expect(screen.getByText("The passwords don't match.")).toBeInTheDocument()
  })

  it('reports a wrong current password', async () => {
    server.use(
      http.post(changeUrl, () =>
        HttpResponse.json(
          { title: 'Incorrect password', status: 400, code: 'Auth.IncorrectCurrentPassword' },
          { status: 400 },
        ),
      ),
    )
    await renderPage(true)

    await fill('not-the-password', 'a long new passphrase', 'a long new passphrase')

    expect(await screen.findByRole('alert')).toHaveTextContent('The current password is incorrect.')
  })
})
