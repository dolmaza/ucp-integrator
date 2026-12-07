import { QueryClient } from '@tanstack/react-query'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it } from 'vitest'
import { env } from '@/shared/config/env'
import { useSessionStore } from '@/shared/session/sessionStore'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { authKeys } from '../api/authQueries'
import type { AdminProfile } from '../types/profile'
import { TwoStepPage } from './TwoStepPage'

const url = (path: string) => new URL(`/admin/auth/two-factor/${path}`, env.VITE_API_URL).toString()

const profile = (twoFactorEnabled: boolean): AdminProfile => ({
  id: '0b7c1f9e-3c1a-4d2e-9f00-2a1b3c4d5e6f',
  email: 'admin@local.dev',
  roles: ['Admin'],
  mustChangePassword: false,
  twoFactorEnabled,
})

function renderPage(twoFactorEnabled: boolean) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: Infinity } } })
  queryClient.setQueryData(authKeys.currentAdmin, profile(twoFactorEnabled))
  return renderWithRouter(TwoStepPage, { path: '/two-step', queryClient })
}

afterEach(() => useSessionStore.getState().end())

describe('TwoStepPage', () => {
  it('sets up an authenticator, turns two-step on with its code and shows the recovery codes once', async () => {
    const codes: string[] = []
    server.use(
      http.post(url('setup'), () =>
        HttpResponse.json({
          key: 'ABCDEFGHIJKLMNOP',
          uri: 'otpauth://totp/UCP%20Integrator:admin@local.dev?secret=ABCDEFGHIJKLMNOP',
        }),
      ),
      http.post(url('enable'), async ({ request }) => {
        const { code } = (await request.json()) as { code: string }
        codes.push(code)
        return code === '123456'
          ? HttpResponse.json({
              recoveryCodes: ['aaaaa-bbbbb', 'ccccc-ddddd'],
              session: {
                accessToken: 'new-token',
                accessTokenExpiresAt: '2026-12-07T12:15:00+00:00',
                profile: profile(true),
              },
            })
          : HttpResponse.json({ title: 'Wrong code', status: 400, code: 'Auth.InvalidSetupCode' }, { status: 400 })
      }),
    )
    await renderPage(false)
    const user = userEvent.setup()

    await user.click(screen.getByRole('button', { name: 'Set up' }))

    expect(await screen.findByText('ABCD EFGH IJKL MNOP')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Open in an authenticator app on this device' })).toHaveAttribute(
      'href',
      expect.stringContaining('otpauth://totp/'),
    )

    await user.click(screen.getByRole('button', { name: 'Turn on' }))
    expect(await screen.findByText('Enter the code.')).toBeInTheDocument()

    await user.type(screen.getByLabelText('Code from the app'), '000000')
    await user.click(screen.getByRole('button', { name: 'Turn on' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('That code is not right.')

    await user.type(screen.getByLabelText('Code from the app'), '123 456')
    await user.click(screen.getByRole('button', { name: 'Turn on' }))

    expect(await screen.findByRole('heading', { name: 'Two-step sign-in is on' })).toBeInTheDocument()
    expect(screen.getByText('aaaaa-bbbbb')).toBeInTheDocument()
    expect(screen.getByText('ccccc-ddddd')).toBeInTheDocument()
    expect(codes).toEqual(['000000', '123456'])
    // Every other session was ended; this browser goes on with the new one.
    expect(useSessionStore.getState().accessToken).toBe('new-token')
  })

  it('turns two-step off with the password', async () => {
    let sent: unknown
    server.use(
      http.post(url('disable'), async ({ request }) => {
        sent = await request.json()
        return HttpResponse.json(profile(false))
      }),
    )
    await renderPage(true)
    const user = userEvent.setup()
    expect(screen.getByText('On')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Turn off' }))
    expect(await screen.findByText('Enter your password.')).toBeInTheDocument()

    await user.type(screen.getByLabelText('Password', { selector: 'input' }), 'Dev!Passw0rd')
    await user.click(screen.getByRole('button', { name: 'Turn off' }))

    expect(await screen.findByRole('button', { name: 'Set up' })).toBeInTheDocument()
    expect(sent).toEqual({ password: 'Dev!Passw0rd' })
  })

  it('says so when the password is wrong and keeps two-step on', async () => {
    server.use(
      http.post(url('disable'), () =>
        HttpResponse.json({ title: 'Wrong', status: 400, code: 'Auth.IncorrectCurrentPassword' }, { status: 400 }),
      ),
    )
    await renderPage(true)
    const user = userEvent.setup()

    await user.type(screen.getByLabelText('Password', { selector: 'input' }), 'nope')
    await user.click(screen.getByRole('button', { name: 'Turn off' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('The current password is incorrect.')
    expect(screen.getByRole('button', { name: 'Turn off' })).toBeInTheDocument()
  })
})
