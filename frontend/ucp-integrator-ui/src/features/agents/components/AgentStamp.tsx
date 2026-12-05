import { useTranslation } from 'react-i18next'
import { Stamp } from '@/components/Stamp'
import type { AgentStatus } from '../api/agentsApi'
import { statusTone } from '../model/agents'

export function AgentStamp({ status }: { status: AgentStatus }) {
  const { t } = useTranslation()
  return <Stamp tone={statusTone[status]}>{t(`agents.status.${status}`)}</Stamp>
}
