import type { QueryClient } from '@tanstack/react-query'
import { createRootRouteWithContext, createRoute, createRouter, Outlet, redirect } from '@tanstack/react-router'
import { AgentPage, AgentsPage } from '@/features/agents'
import { AuditEntryPage, AuditPage, auditSearchSchema } from '@/features/audit'
import { ChangePasswordPage, redirectSearchSchema, resolveSession, SignInPage, TwoStepPage } from '@/features/auth'
import { ConnectorPage, connectorSearchSchema } from '@/features/connector'
import { DeliveryPage, MonitoringPage, monitoringSearchSchema } from '@/features/monitoring'
import { OverviewPage } from '@/features/overview'
import { PaymentsPage } from '@/features/payments'
import { IdentityPage } from '@/features/identity'
import { SecurityPage } from '@/features/security'
import { FulfillmentPage, StoreSettingsPage } from '@/features/store'
import { onSessionLost } from '@/shared/session/sessionEvents'
import { queryClient } from './queryClient'
import { AppShell } from './shell/AppShell'
import { StatusPage } from './shell/StatusPage'

const rootRoute = createRootRouteWithContext<{ queryClient: QueryClient }>()({
  component: Outlet,
  notFoundComponent: () => <StatusPage kind="notFound" />,
  errorComponent: () => <StatusPage kind="crash" />,
})

const signInRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/login',
  validateSearch: redirectSearchSchema,
  beforeLoad: async ({ context, search }) => {
    if (search.reason === 'expired') return
    const admin = await resolveSession(context.queryClient)
    if (admin) throw redirect({ href: admin.mustChangePassword ? '/change-password' : (search.redirect ?? '/') })
  },
  component: function SignInRoute() {
    return <SignInPage search={signInRoute.useSearch()} />
  },
})

const changePasswordRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/change-password',
  beforeLoad: async ({ context, location }) => {
    if (!(await resolveSession(context.queryClient))) {
      throw redirect({ to: '/login', search: { redirect: location.href } })
    }
  },
  component: ChangePasswordPage,
})

const twoStepRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/two-step',
  beforeLoad: async ({ context, location }) => {
    const admin = await resolveSession(context.queryClient)
    if (!admin) throw redirect({ to: '/login', search: { redirect: location.href } })
    if (admin.mustChangePassword) throw redirect({ to: '/change-password' })
  },
  component: TwoStepPage,
})

const shellRoute = createRoute({
  getParentRoute: () => rootRoute,
  id: 'console',
  beforeLoad: async ({ context, location }) => {
    const admin = await resolveSession(context.queryClient)
    if (!admin) throw redirect({ to: '/login', search: { redirect: location.href } })
    if (admin.mustChangePassword) throw redirect({ to: '/change-password' })
    return { admin }
  },
  component: function ConsoleRoute() {
    return <AppShell admin={shellRoute.useRouteContext().admin} />
  },
})

const overviewRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/',
  component: OverviewPage,
})

const connectorRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/connector',
  validateSearch: connectorSearchSchema,
  component: function ConnectorRoute() {
    return <ConnectorPage search={connectorRoute.useSearch()} />
  },
})

const fulfillmentRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/fulfillment',
  component: FulfillmentPage,
})

const agentsRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/agents',
  component: AgentsPage,
})

const agentRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/agents/$agentId',
  component: function AgentRoute() {
    return <AgentPage agentId={agentRoute.useParams().agentId} />
  },
})

const paymentsRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/payments',
  component: PaymentsPage,
})

const securityRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/security',
  component: SecurityPage,
})

const identityRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/identity',
  component: IdentityPage,
})

const monitoringRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/monitoring',
  validateSearch: monitoringSearchSchema,
  component: function MonitoringRoute() {
    return <MonitoringPage search={monitoringRoute.useSearch()} />
  },
})

const deliveryRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/monitoring/webhooks/$deliveryId',
  component: function DeliveryRoute() {
    return <DeliveryPage deliveryId={deliveryRoute.useParams().deliveryId} />
  },
})

const auditRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/audit',
  validateSearch: auditSearchSchema,
  component: function AuditRoute() {
    return <AuditPage search={auditRoute.useSearch()} />
  },
})

const auditEntryRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/audit/$entryId',
  component: function AuditEntryRoute() {
    return <AuditEntryPage entryId={auditEntryRoute.useParams().entryId} />
  },
})

const settingsRoute = createRoute({
  getParentRoute: () => shellRoute,
  path: '/settings',
  component: StoreSettingsPage,
})

export const router = createRouter({
  routeTree: rootRoute.addChildren([
    signInRoute,
    changePasswordRoute,
    twoStepRoute,
    shellRoute.addChildren([
      overviewRoute,
      connectorRoute,
      paymentsRoute,
      fulfillmentRoute,
      agentsRoute,
      agentRoute,
      securityRoute,
      identityRoute,
      monitoringRoute,
      deliveryRoute,
      auditRoute,
      auditEntryRoute,
      settingsRoute,
    ]),
  ]),
  context: { queryClient },
  defaultPreload: 'intent',
})

onSessionLost(() => {
  void router.navigate({ to: '/login', search: { redirect: router.state.location.href, reason: 'expired' } })
})

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router
  }
}
