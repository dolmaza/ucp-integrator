import { useTranslation } from 'react-i18next'
import { Stamp } from '@/components/Stamp'
import { toneOf } from '../model/audit'

export function OutcomeStamp({ outcome }: { outcome: string }) {
  const { t } = useTranslation()
  return <Stamp tone={toneOf(outcome)}>{t(`audit.outcomes.${outcome}`, { defaultValue: outcome })}</Stamp>
}
