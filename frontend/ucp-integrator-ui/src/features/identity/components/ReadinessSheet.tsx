import { useTranslation } from 'react-i18next'
import { Sheet } from '@/components/Sheet'
import { Stamp } from '@/components/Stamp'
import type { IdentitySettings } from '../api/identityApi'

/** What must be in place before agents are offered linking, one stamped line each. */
export function ReadinessSheet({ settings }: { settings: IdentitySettings }) {
  const { t } = useTranslation()
  const { status } = settings
  const checks = [
    { key: 'switch', ready: settings.enabled },
    { key: 'sender', ready: settings.smsSender !== null },
    { key: 'emailSender', ready: settings.emailSender !== null },
    { key: 'sms', ready: status.smsReady && status.emailReady },
    { key: 'connector', ready: status.connectorReady },
  ] as const

  return (
    <Sheet
      title={t('identity.readiness.title')}
      intro={t('identity.readiness.intro')}
      actions={
        <span role="status">
          <Stamp tone={status.active ? 'cleared' : 'void'}>
            {t(status.active ? 'identity.readiness.offered' : 'identity.readiness.notOffered')}
          </Stamp>
        </span>
      }
    >
      <ul className="divide-y divide-rule-soft px-5 sm:px-6">
        {checks.map(({ key, ready }) => (
          <li key={key} className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 py-3.5">
            <div className="min-w-0 flex-1 basis-64">
              <p className="text-sm font-bold">{t(`identity.readiness.${key}.label`)}</p>
              <p className="mt-0.5 text-sm text-pretty text-ink-muted">
                {t(`identity.readiness.${key}.${ready ? 'ready' : 'missing'}`)}
              </p>
            </div>
            <Stamp tone={ready ? 'cleared' : 'void'}>
              {t(ready ? 'identity.readiness.ready' : 'identity.readiness.notYet')}
            </Stamp>
          </li>
        ))}
      </ul>
      <div className="flex flex-col gap-2 border-t border-rule-soft px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">
        <p>{t(status.savedAddresses ? 'identity.readiness.addresses' : 'identity.readiness.noAddresses')}</p>
        <p>{t(status.savedCards ? 'identity.readiness.cards' : 'identity.readiness.noCards')}</p>
        {status.issuer && (
          <p>
            {t('identity.readiness.metadata')}{' '}
            <code className="font-mono text-xs break-all text-ink">
              {status.issuer}/.well-known/oauth-authorization-server
            </code>
          </p>
        )}
      </div>
    </Sheet>
  )
}
