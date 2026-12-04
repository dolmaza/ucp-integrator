import { createRootRoute, createRoute, createRouter, Outlet } from '@tanstack/react-router'
import { OverviewPage } from '@/features/overview'

const rootRoute = createRootRoute({ component: Outlet })

const overviewRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/',
  component: OverviewPage,
})

export const router = createRouter({ routeTree: rootRoute.addChildren([overviewRoute]) })

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router
  }
}
