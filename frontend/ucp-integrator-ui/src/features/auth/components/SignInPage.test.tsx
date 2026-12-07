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
    twoFactorEnabled: false,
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

  it('asks for the authenticator code when the account has two-step sign-in, then signs in with it', async () => {
    const sent: unknown[] = []
    server.use(
      http.post(loginUrl, async ({ request }) => {
        const body = (await request.json()) as { code?: string }
        sent.push(body)
        if (!body.code) {
          return HttpResponse.json(
            { title: 'Code needed', status: 401, code: 'Auth.SecondFactorRequired' },
            { status: 401 },
          )
        }
        return body.code === '123456'
          ? HttpResponse.json(session(false))
          : HttpResponse.json({ title: 'Wrong code', status: 401, code: 'Auth.InvalidSecondFactor' }, { status: 401 })
      }),
    )
    await renderSignIn({ redirect: '/connector' })
    expect(screen.queryByLabelText('Code from your authenticator app')).not.toBeInTheDocument()

    await submit('admin@local.dev', 'Dev!Passw0rd')

    // Asking for the code is the next step, not a failure: no alert, and the password stays.
    const code = await screen.findByLabelText('Code from your authenticator app')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Password', { selector: 'input' })).toHaveValue('Dev!Passw0rd')

    const user = userEvent.setup()
    await user.type(code, '000000')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('That code is not right.')
    expect(screen.getByLabelText('Password', { selector: 'input' })).toHaveValue('Dev!Passw0rd')

    await user.type(screen.getByLabelText('Code from your authenticator app'), '123456')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('Landed on /connector')).toBeInTheDocument()
    expect(sent).toEqual([
      { email: 'admin@local.dev', password: 'Dev!Passw0rd' },
      { email: 'admin@local.dev', password: 'Dev!Passw0rd', code: '000000' },
      { email: 'admin@local.dev', password: 'Dev!Passw0rd', code: '123456' },
    ])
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
