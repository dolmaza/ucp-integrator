import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Sheet } from '@/components/Sheet'
import { Stamp } from '@/components/Stamp'
import { useLinks, useRevokeLink } from '../api/identityQueries'
import { identityErrorKey } from '../model/identity'

/** The shoppers who linked their store account to an agent. Phones are only ever shown masked. */
export function LinksSheet({ canEdit }: { canEdit: boolean }) {
  const { t, i18n } = useTranslation()
  const [includeRevoked, setIncludeRevoked] = useState(false)
  const links = useLinks(includeRevoked)
  const revoke = useRevokeLink()
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })

  return (
    <Sheet
      title={t('identity.links.title')}
      intro={t('identity.links.intro')}
      actions={
        <label className="flex min-h-11 items-center gap-2.5 text-sm has-enabled:cursor-pointer">
          <input
            type="checkbox"
            className="size-4"
            checked={includeRevoked}
            onChange={(event) => setIncludeRevoked(event.target.checked)}
          />
          {t('identity.links.showRevoked')}
        </label>
      }
    >
      {revoke.isError && (
        <div className="px-5 pt-4 sm:px-6">
          <Alert>{t(identityErrorKey(revoke.error))}</Alert>
        </div>
      )}
      {links.isPending ? (
        <p role="status" className="px-5 py-4 text-sm text-ink-muted sm:px-6">
          {t('identity.loading')}
        </p>
      ) : links.isError ? (
        <div className="px-5 py-4 sm:px-6">
          <Alert>{t('identity.errors.load')}</Alert>
        </div>
      ) : links.data.length === 0 ? (
        <p className="px-5 py-5 text-sm text-pretty text-ink-muted sm:px-6">{t('identity.links.none')}</p>
      ) : (
        <table className="w-full text-sm">
          <caption className="sr-only">{t('identity.links.title')}</caption>
          <thead className="max-sm:sr-only">
            <tr className="text-left text-xs text-ink-muted">
              <th scope="col" className="px-5 py-2.5 font-normal sm:pl-6">
                {t('identity.links.phone')}
              </th>
              <th scope="col" className="px-3 py-2.5 font-normal">
                {t('identity.links.agent')}
              </th>
              <th scope="col" className="px-3 py-2.5 font-normal">
                {t('identity.links.linkedAt')}
              </th>
              <th scope="col" className="px-5 py-2.5 text-right font-normal sm:pr-6">
                {t('identity.links.state')}
              </th>
            </tr>
          </thead>
          <tbody className="divide-y divide-rule-soft border-t border-rule-soft">
            {links.data.map((link) => (
              <tr key={link.id} className="max-sm:flex max-sm:flex-col max-sm:gap-1 max-sm:px-5 max-sm:py-3.5">
                <td className="align-top sm:py-3.5 sm:pr-3 sm:pl-6">
                  <span className="text-base font-bold tabular-nums">{link.maskedPhone}</span>
                  <span className="block text-xs text-ink-muted">
                    {t('identity.links.customer')} <span className="font-mono">{link.customerRef}</span>
                  </span>
                </td>
                <td className="align-top sm:px-3 sm:py-3.5">
                  {link.agentName}
                  <span className="block text-xs text-ink-muted">{link.clientName}</span>
                </td>
                <td className="align-top tabular-nums sm:px-3 sm:py-3.5">
                  {dates.format(new Date(link.linkedAt))}
                  <span className="block text-xs text-ink-muted">
                    {link.lastUsedAt
                      ? t('identity.links.lastUsed', { when: dates.format(new Date(link.lastUsedAt)) })
                      : t('identity.links.neverUsed')}
                  </span>
                </td>
                <td className="align-top sm:py-3.5 sm:pr-6 sm:pl-3 sm:text-right">
                  <div className="flex flex-wrap items-center gap-3 sm:flex-col sm:items-end">
                    <Stamp tone={link.revokedAt ? 'void' : 'cleared'}>
                      {t(link.revokedAt ? 'identity.links.revoked' : 'identity.links.linked')}
                    </Stamp>
                    {canEdit && !link.revokedAt && (
                      <ConfirmButton
                        variant="quiet"
                        label={t('identity.links.unlink')}
                        question={t('identity.links.unlinkQuestion', { phone: link.maskedPhone })}
                        confirmLabel={t('identity.links.unlinkConfirm')}
                        tone="danger"
                        disabled={revoke.isPending}
                        onConfirm={() => revoke.mutate(link.id)}
                      />
                    )}
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Sheet>
  )
}
