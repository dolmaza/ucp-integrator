import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { api, call, entry, signedInAs } from '../test/auditFixtures'
import { AuditEntryPage } from './AuditEntryPage'

const completed = call()
const record = entry(completed)
const EntryPage = () => <AuditEntryPage entryId={completed.id} />

describe('AuditEntryPage', () => {
  it('shows the call and its payloads masked, with no reveal for an integrator', async () => {
    server.use(
      signedInAs(['Integrator']),
      http.get(api(`/admin/audit/${completed.id}`), () => HttpResponse.json(record)),
    )

    await renderWithRouter(EntryPage)

    expect(await screen.findByRole('heading', { name: 'complete_checkout', level: 1 })).toBeInTheDocument()
    expect(screen.getByText('Success')).toBeInTheDocument()
    const facts = screen.getByRole('region', { name: 'The call' })
    expect(facts).toHaveTextContent('req-7f3a')
    expect(facts).toHaveTextContent('chk_123')
    expect(screen.getByRole('region', { name: 'Request (masked)' })).toHaveTextContent('j•••@example.com')
    expect(screen.getByText('Nobody has revealed this call.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Reveal personal data' })).not.toBeInTheDocument()
  })

  it('reveals for an admin only once confirmed, then lists the reveal', async () => {
    let revealed = false
    server.use(
      signedInAs(['Admin']),
      http.get(api(`/admin/audit/${completed.id}`), () =>
        HttpResponse.json(
          revealed
            ? { ...record, reveals: [{ adminEmail: 'admin@local.dev', revealedAt: '2026-12-05T10:00:00+00:00' }] }
            : record,
        ),
      ),
      http.post(api(`/admin/audit/${completed.id}/reveal`), () => {
        revealed = true
        return HttpResponse.json({
          id: completed.id,
          request: '{"buyer":{"email":"jane@example.com","phone":"+995555123456"}}',
          response: '{"id":"chk_123","status":"completed"}',
          revealedAt: '2026-12-05T10:00:00+00:00',
        })
      }),
    )

    await renderWithRouter(EntryPage)

    await userEvent.click(await screen.findByRole('button', { name: 'Reveal personal data' }))
    expect(revealed).toBe(false)
    const ask = screen.getByRole('group', { name: 'Reveal this call unmasked?' })
    await userEvent.click(within(ask).getByRole('button', { name: 'Reveal and record' }))

    expect(await screen.findByRole('region', { name: 'Request' })).toHaveTextContent('jane@example.com')
    expect(screen.getByText(/Your reveal was recorded/)).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('region', { name: 'Reveals' })).toHaveTextContent('admin@local.dev'))
  })

  it('offers no reveal when the call kept no sealed copy', async () => {
    server.use(
      signedInAs(['Admin']),
      http.get(api(`/admin/audit/${completed.id}`), () => HttpResponse.json({ ...record, revealable: false })),
    )

    await renderWithRouter(EntryPage)

    expect(await screen.findByRole('heading', { name: 'complete_checkout', level: 1 })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Reveal personal data' })).not.toBeInTheDocument()
  })

  it('says when the call is gone', async () => {
    server.use(
      signedInAs(['Viewer']),
      http.get(api(`/admin/audit/${completed.id}`), () =>
        HttpResponse.json({ title: 'Not found', code: 'Audit.NotFound' }, { status: 404 }),
      ),
    )

    await renderWithRouter(EntryPage)

    expect(await screen.findByText(/There is no such call/)).toBeInTheDocument()
  })
})
