import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { useSearch } from '@tanstack/react-router'
import { describe, expect, it } from 'vitest'
import { renderWithRouter } from '@/shared/test/renderWithRouter'
import { server } from '@/shared/test/server'
import { api, call, signedInAs } from '../test/auditFixtures'
import { auditSearchSchema } from '../api/auditApi'
import { AuditPage as Page } from './AuditPage'

/** As the app's route renders it: the address's search, validated. */
function AuditPage() {
  return <Page search={auditSearchSchema.parse(useSearch({ strict: false }))} />
}

const refused = call({ outcome: 'refused', errorCode: 'mandate_amount_exceeded', resourceStatus: 'ready_for_complete' })
const searched = call({ operation: 'search_catalog', transport: 'mcp', resourceId: null, resourceStatus: null })

describe('AuditPage', () => {
  it('lists calls newest first with their outcome stamped, and links each to its entry', async () => {
    server.use(
      signedInAs(['Viewer']),
      http.get(api('/admin/audit'), () => HttpResponse.json({ items: [refused, searched], nextCursor: null })),
    )

    await renderWithRouter(AuditPage)

    const register = await screen.findByRole('region', { name: 'Calls' })
    const [first, second] = within(register).getAllByRole('listitem')
    expect(within(register).getByRole('link', { name: 'complete_checkout' })).toHaveAttribute(
      'href',
      `/audit/${refused.id}`,
    )
    expect(first).toHaveTextContent('Refused')
    expect(first).toHaveTextContent('mandate_amount_exceeded')
    expect(second).toHaveTextContent('MCP')
    expect(within(register).queryByRole('navigation')).not.toBeInTheDocument()
  })

  it('pages older with the cursor and comes back to the newest', async () => {
    const asked: (string | null)[] = []
    server.use(
      signedInAs(['Viewer']),
      http.get(api('/admin/audit'), ({ request }) => {
        const before = new URL(request.url).searchParams.get('before')
        asked.push(before)
        return before
          ? HttpResponse.json({ items: [searched], nextCursor: null })
          : HttpResponse.json({ items: [refused], nextCursor: 'cursor-1' })
      }),
    )

    await renderWithRouter(AuditPage)

    const pages = await screen.findByRole('navigation', { name: 'Call pages' })
    expect(within(pages).getByRole('button', { name: 'Newest' })).toBeDisabled()
    await userEvent.click(within(pages).getByRole('button', { name: 'Older' }))
    expect(await screen.findByRole('link', { name: 'search_catalog' })).toBeInTheDocument()
    expect(asked).toContain('cursor-1')
    expect(within(pages).getByRole('button', { name: 'Older' })).toBeDisabled()

    await userEvent.click(within(pages).getByRole('button', { name: 'Newest' }))
    expect(await screen.findByRole('link', { name: 'complete_checkout' })).toBeInTheDocument()
  })

  it('sends the filters in the address to the API, and an exact id typed into the search', async () => {
    const queries: URLSearchParams[] = []
    server.use(
      signedInAs(['Viewer']),
      http.get(api('/admin/audit'), ({ request }) => {
        queries.push(new URL(request.url).searchParams)
        return HttpResponse.json({ items: [], nextCursor: null })
      }),
    )

    await renderWithRouter(AuditPage, { path: '/under-test?operation=complete_checkout&outcome=refused' })

    expect(await screen.findByText('No call matches. Try a wider filter.')).toBeInTheDocument()
    expect(queries.at(-1)?.get('operation')).toBe('complete_checkout')
    expect(queries.at(-1)?.get('outcome')).toBe('refused')
    expect(screen.getByRole('button', { name: 'Refused' })).toHaveAttribute('aria-pressed', 'true')

    await userEvent.type(screen.getByRole('searchbox', { name: 'Find a call' }), 'req-7f3a{Enter}')
    await waitFor(() => expect(queries.at(-1)?.get('q')).toBe('req-7f3a'))
    expect(queries.at(-1)?.get('operation')).toBe('complete_checkout')
  })

  it('says so when no agent has called yet', async () => {
    server.use(
      signedInAs(['Viewer']),
      http.get(api('/admin/audit'), () => HttpResponse.json({ items: [], nextCursor: null })),
    )

    await renderWithRouter(AuditPage)

    expect(await screen.findByText('No agent has called the gateway yet.')).toBeInTheDocument()
  })
})
