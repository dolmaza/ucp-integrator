import {
  Activity,
  Bot,
  Cable,
  CreditCard,
  Fingerprint,
  KeyRound,
  LayoutGrid,
  ScrollText,
  Settings,
  Truck,
  type LucideIcon,
} from 'lucide-react'

export type NavArea = { key: string; icon: LucideIcon } & (
  | {
      to:
        | '/'
        | '/connector'
        | '/payments'
        | '/fulfillment'
        | '/agents'
        | '/security'
        | '/identity'
        | '/monitoring'
        | '/audit'
        | '/settings'
    }
  | { phase: number }
)

/** Every area of PLAN.md §4, in console order; areas not built yet carry the phase that delivers them. */
export const navAreas: readonly NavArea[] = [
  { key: 'overview', icon: LayoutGrid, to: '/' },
  { key: 'connector', icon: Cable, to: '/connector' },
  { key: 'payments', icon: CreditCard, to: '/payments' },
  { key: 'fulfillment', icon: Truck, to: '/fulfillment' },
  { key: 'agents', icon: Bot, to: '/agents' },
  { key: 'security', icon: KeyRound, to: '/security' },
  { key: 'identity', icon: Fingerprint, to: '/identity' },
  { key: 'monitoring', icon: Activity, to: '/monitoring' },
  { key: 'audit', icon: ScrollText, to: '/audit' },
  { key: 'settings', icon: Settings, to: '/settings' },
]
