import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { useSessionStore } from '@/shared/session/sessionStore'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import type { RedirectSearch } from '../types/forms'
import { SignInPage } from './SignInPage'

const loginUrl = new URL('/admin/auth/login', env.VITE_API_URL).toString()

const session = (mustChangePassword: boolean) => ({
  accessToken: 'access-token',
  accessTokenExpiresAt: '2026-12-04T12:15:00+00:00',
  profile: {
    id: '0b7c1f9e-3c1a-4d2e-9f00-2a1b3c4d5e6f',
    email: 'admin@local.dev',
    roles: ['Admin'],
    mustChangePassword,
  },
})

function renderSignIn(search: RedirectSearch = {}) {
  return renderWithRouter(() => <SignInPage search={search} />, { path: '/login' })
}

async function submit(email: string, password: string) {
  const user = userEvent.setup()
  await user.type(screen.getByLabelText('Email'), email)
  await user.type(screen.getByLabelText('Password', { selector: 'input' }), password)
  await user.click(screen.getByRole('button', { name: 'Sign in' }))
}

afterEach(() => useSessionStore.getState().end())

describe('SignInPage', () => {
  it('starts the session and goes to the requested page', async () => {
    server.use(http.post(loginUrl, () => HttpResponse.json(session(false))))
    await renderSignIn({ redirect: '/connector' })

    await submit('admin@local.dev', 'Dev!Passw0rd')

    expect(await screen.findByText('Landed on /connector')).toBeInTheDocument()
    expect(useSessionStore.getState().accessToken).toBe('access-token')
  })

  it('sends an account with a temporary password to the password change', async () => {
    server.use(http.post(loginUrl, () => HttpResponse.json(session(true))))
    await renderSignIn({ redirect: '/connector' })

    await submit('firstrun@local.dev', 'Dev!Passw0rd')

    expect(await screen.findByText('Landed on /change-password')).toBeInTheDocument()
  })

  it('shows a generic message and clears the password when the credentials are wrong', async () => {
    server.use(
      http.post(loginUrl, () =>
        HttpResponse.json(
          { title: 'Invalid credentials', status: 401, code: 'Auth.InvalidCredentials' },
          { status: 401 },
        ),
      ),
    )
    await renderSignIn()

    await submit('admin@local.dev', 'wrong-password')

    expect(await screen.findByRole('alert')).toHaveTextContent('The email or password is incorrect.')
    expect(screen.getByLabelText('Password', { selector: 'input' })).toHaveValue('')
  })

  it('tells the admin to wait when the gateway rate-limits sign-in', async () => {
    server.use(http.post(loginUrl, () => new HttpResponse(null, { status: 429 })))
    await renderSignIn()

    await submit('admin@local.dev', 'Dev!Passw0rd')

    expect(await screen.findByRole('alert')).toHaveTextContent('Too many attempts')
  })

  it('validates the fields before calling the gateway', async () => {
    await renderSignIn()

    await userEvent.setup().click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('Enter your email address.')).toBeInTheDocument()
    expect(screen.getByText('Enter your password.')).toBeInTheDocument()
  })

  it('explains why the admin is back on the sign-in page after the session expired', async () => {
    await renderSignIn({ reason: 'expired' })

    expect(screen.getByRole('alert')).toHaveTextContent('Your session ended. Sign in again.')
  })
})
