import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  RouterProvider,
} from '@tanstack/react-router'
import { render, screen } from '@testing-library/react'
import type { FunctionComponent } from 'react'

const destinations = [
  '/',
  '/login',
  '/change-password',
  '/connector',
  '/fulfillment',
  '/agents',
  '/security',
  '/monitoring',
  '/audit',
  '/settings',
] as const

/**
 * Renders a page at `path` inside a real router. Every other app path renders a marker
 * ("Landed on /x"), so tests can assert where a page navigated without the real route tree.
 */
export async function renderWithRouter(
  Page: FunctionComponent,
  { path = '/under-test', queryClient }: { path?: string; queryClient?: QueryClient } = {},
) {
  const client = queryClient ?? new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const rootRoute = createRootRoute({ component: Outlet })
  const pathname = path.split('?')[0] ?? path
  const routes = [
    createRoute({ getParentRoute: () => rootRoute, path: pathname, component: Page }),
    ...destinations
      .filter((to) => to !== pathname)
      .map((to) => createRoute({ getParentRoute: () => rootRoute, path: to, component: () => <p>Landed on {to}</p> })),
  ]
  const router = createRouter({
    routeTree: rootRoute.addChildren(routes),
    history: createMemoryHistory({ initialEntries: [path] }),
  })

  const result = render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
  await screen.findByRole('main', {}, { timeout: 2000 }).catch(() => undefined)
  return { ...result, router, queryClient: client }
}
