import { useTranslation } from 'react-i18next'
import { useGatewayHealth } from '../api/useGatewayHealth'
import { StatusField } from './StatusField'

export function GatewayStatus() {
  const { t } = useTranslation()
  const { data: healthy, isPending } = useGatewayHealth()

  const state = isPending
    ? ({ tone: 'pending', stamp: 'checking', detail: 'gatewayChecking' } as const)
    : healthy
      ? ({ tone: 'cleared', stamp: 'online', detail: 'gatewayOnline' } as const)
      : ({ tone: 'refused', stamp: 'unreachable', detail: 'gatewayOffline' } as const)

  return (
    <StatusField
      live
      label={t('overview.status.gateway')}
      tone={state.tone}
      stamp={t(`overview.stamps.${state.stamp}`)}
      detail={t(`overview.status.${state.detail}`)}
    />
  )
}
