import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Sheet } from '@/components/Sheet'
import { Stamp, type StampTone } from '@/components/Stamp'
import type { SigningKey } from '../api/securityApi'
import { useRevokeSigningKey, useRotateSigningKey, useSigningKeys } from '../api/securityQueries'
import { securityErrorKey } from '../model/policy'

const tones = { active: 'cleared', retired: 'pending', revoked: 'void' } satisfies Record<
  SigningKey['status'],
  StampTone
>

/**
 * The gateway's seals: the active key signs every UCP response, and retired keys stay in the business
 * profile through their grace period so agents can still check responses signed just before a rotation.
 */
export function SigningKeysSheet({ canEdit }: { canEdit: boolean }) {
  const { t, i18n } = useTranslation()
  const keys = useSigningKeys()
  const rotate = useRotateSigningKey()
  const revoke = useRevokeSigningKey()
  const [notice, setNotice] = useState('')
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })
  const error = rotate.error ?? revoke.error

  return (
    <Sheet
      title={t('security.keys.title')}
      intro={t('security.keys.intro')}
      actions={
        canEdit ? (
          <ConfirmButton
            label={t('security.keys.rotate')}
            question={t('security.keys.rotateQuestion')}
            confirmLabel={t('security.keys.rotateConfirm')}
            disabled={rotate.isPending}
            onConfirm={() =>
              rotate.mutate(undefined, {
                onSuccess: (key) => setNotice(t('security.keys.rotated', { keyId: key.keyId })),
              })
            }
          />
        ) : undefined
      }
    >
      {(keys.isError || error) && (
        <div className="px-5 pt-4 sm:px-6">
          <Alert>{keys.isError ? t('security.errors.loadKeys') : t(securityErrorKey(error))}</Alert>
        </div>
      )}
      {keys.isPending ? (
        <p role="status" className="px-5 py-4 text-sm text-ink-muted sm:px-6">
          {t('security.loading')}
        </p>
      ) : (
        <ul className="flex flex-col">
          {keys.data?.length === 0 && (
            <li className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">{t('security.keys.empty')}</li>
          )}
          {keys.data?.map((key) => (
            <li
              key={key.keyId}
              className="grid gap-x-5 gap-y-2 border-b border-rule-soft px-5 py-4 last:border-b-0 sm:px-6 md:grid-cols-[minmax(0,1fr)_auto] md:items-center"
            >
              <div className="flex min-w-0 flex-col gap-1.5">
                <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
                  <Stamp tone={tones[key.status]}>{t(`security.keys.status.${key.status}`)}</Stamp>
                  <span className="text-xs text-ink-muted">
                    {key.algorithm} · {key.curve}
                  </span>
                </div>
                <p className="font-mono text-sm break-all">{key.keyId}</p>
                <p className="text-xs text-pretty text-ink-muted tabular-nums">{lifeline(key)}</p>
              </div>
              {canEdit && key.status === 'retired' && (
                <ConfirmButton
                  tone="danger"
                  label={t('security.keys.revoke')}
                  question={t('security.keys.revokeQuestion')}
                  confirmLabel={t('security.keys.revoke')}
                  disabled={revoke.isPending}
                  onConfirm={() =>
                    revoke.mutate(key.keyId, {
                      onSuccess: () => setNotice(t('security.keys.revoked', { keyId: key.keyId })),
                    })
                  }
                />
              )}
            </li>
          ))}
        </ul>
      )}
      <p role="status" className="px-5 text-sm font-semibold break-all empty:hidden sm:px-6 [&:not(:empty)]:pb-5">
        {notice}
      </p>
    </Sheet>
  )

  function lifeline(key: SigningKey) {
    const created = t('security.keys.created', { when: dates.format(new Date(key.createdAt)) })
    if (key.status === 'revoked' && key.revokedAt) {
      return `${created} · ${t('security.keys.revokedAt', { when: dates.format(new Date(key.revokedAt)) })}`
    }
    if (key.status === 'retired' && key.publishedUntil) {
      const until = new Date(key.publishedUntil)
      return `${created} · ${t(until > new Date() ? 'security.keys.publishedUntil' : 'security.keys.withdrawnAt', { when: dates.format(until) })}`
    }
    return `${created} · ${t('security.keys.signing')}`
  }
}
