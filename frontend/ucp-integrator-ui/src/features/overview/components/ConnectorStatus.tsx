import { useTranslation } from 'react-i18next'
import { useConnectorSummary } from '@/features/connector'
import { StageStrip } from './StageStrip'
import { StatusField } from './StatusField'

/** The store platform and its published connector, as the connector workspace last left them. */
export function ConnectorStatus() {
  const { t } = useTranslation()
  const { data: connector, isPending, isError } = useConnectorSummary()

  if (isPending || isError) {
    const stamp = isPending ? 'checking' : 'unknown'
    return (
      <>
        <StatusField
          label={t('overview.status.store')}
          tone="void"
          stamp={t(`overview.stamps.${stamp}`)}
          detail={t('overview.status.connectorUnknown')}
        />
        <StatusField
          label={t('overview.status.connector')}
          tone="void"
          stamp={t(`overview.stamps.${stamp}`)}
          detail={t('overview.status.connectorUnknown')}
        >
          <StageStrip reached={null} />
        </StatusField>
      </>
    )
  }

  if (!connector) {
    return (
      <>
        <StatusField
          label={t('overview.status.store')}
          tone="void"
          stamp={t('overview.stamps.notConnected')}
          detail={t('overview.status.storeDetail')}
        />
        <StatusField
          label={t('overview.status.connector')}
          tone="void"
          stamp={t('overview.stamps.none')}
          detail={t('overview.status.connectorDetail')}
        >
          <StageStrip reached={null} />
        </StatusField>
      </>
    )
  }

  const live = connector.activeVersion
  const newest = connector.versions[0]
  return (
    <>
      <StatusField
        label={t('overview.status.store')}
        tone={live === null ? 'pending' : 'cleared'}
        stamp={t(live === null ? 'overview.stamps.settingUp' : 'overview.stamps.connected')}
        detail={t(live === null ? 'overview.status.storeSettingUp' : 'overview.status.storeConnected', {
          name: connector.name,
        })}
      />
      <StatusField
        label={t('overview.status.connector')}
        tone={live === null ? 'void' : connector.activeManifest?.isComplete === false ? 'pending' : 'cleared'}
        stamp={live === null ? t('overview.stamps.none') : t('overview.stamps.version', { number: live })}
        detail={
          live === null
            ? t('overview.status.connectorDraft', { number: newest?.number ?? 1 })
            : t(
                connector.activeManifest?.isComplete === false
                  ? 'overview.status.connectorPartial'
                  : 'overview.status.connectorLive',
              )
        }
      >
        <StageStrip reached={live !== null ? 'published' : (newest?.status ?? null)} />
      </StatusField>
    </>
  )
}
