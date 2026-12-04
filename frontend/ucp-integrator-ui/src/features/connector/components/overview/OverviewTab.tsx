import { useTranslation } from 'react-i18next'
import { CapabilityMatrix } from './CapabilityMatrix'
import { VersionHistory } from './VersionHistory'
import { useWorkspace } from '../workspace'

export function OverviewTab() {
  const { t } = useTranslation()
  const { connector, version, contracts } = useWorkspace()
  const live = connector.activeManifest

  return (
    <div className="flex flex-col gap-8">
      <CapabilityMatrix
        manifest={version.manifest}
        contracts={contracts}
        title={t('connector.capabilities.title', { number: version.number })}
        intro={
          version.isActive
            ? t('connector.capabilities.introLive')
            : live
              ? t('connector.capabilities.introCompare', { number: connector.activeVersion })
              : t('connector.capabilities.introNotLive')
        }
      />
      <VersionHistory />
    </div>
  )
}
