import { useBlocker } from '@tanstack/react-router'
import { useEffect, useId } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'

type SaveBarProps = {
  /** What the unsaved edits are to, as the bar names them: "store settings", "shipping options". */
  subject: string
  saving: boolean
  error: string | null
  /** Set when someone else saved first: the only way on is to reload their version. */
  stale: boolean
  onSave: () => void
  onRevert: () => void
  onReload: () => void
}

/**
 * Rides the bottom of the viewport while the page holds unsaved edits, and asks before leaving drops
 * them. Rendered only while there are edits, so it never blocks a clean page.
 */
export function SaveBar({ subject, saving, error, stale, onSave, onRevert, onReload }: SaveBarProps) {
  const { t } = useTranslation()
  const leaveId = useId()
  const blocker = useBlocker({ shouldBlockFn: () => true, enableBeforeUnload: true, withResolver: true })

  useEffect(() => {
    if (blocker.status === 'blocked') document.getElementById(leaveId)?.focus()
  }, [blocker.status, leaveId])

  return (
    <div
      role="region"
      aria-label={t('store.unsaved.label')}
      className="sticky bottom-0 z-20 border border-navy-900 bg-sheet shadow-[0_-12px_32px_-8px_rgb(20_31_58/0.28)]"
    >
      {blocker.status === 'blocked' ? (
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 px-5 py-3 sm:px-6">
          <p className="mr-auto text-sm font-semibold text-pretty">{t('store.unsaved.leaveQuestion', { subject })}</p>
          <Button id={leaveId} variant="danger" onClick={blocker.proceed}>
            {t('store.unsaved.leave')}
          </Button>
          <Button variant="secondary" onClick={blocker.reset}>
            {t('store.unsaved.stay')}
          </Button>
        </div>
      ) : (
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 px-5 py-3 sm:px-6">
          <p className="mr-auto text-sm text-pretty">
            <span className="font-semibold">{t('store.unsaved.title')}</span>{' '}
            <span className="text-ink-muted">{t('store.unsaved.detail', { subject })}</span>
          </p>
          <div className="flex flex-wrap items-center gap-2">
            {stale ? (
              <Button onClick={onReload}>{t('store.unsaved.reload')}</Button>
            ) : (
              <Button disabled={saving} onClick={onSave}>
                {saving ? t('store.unsaved.saving') : t('store.unsaved.save')}
              </Button>
            )}
            <Button variant="quiet" disabled={saving} onClick={onRevert}>
              {t('store.unsaved.revert')}
            </Button>
          </div>
        </div>
      )}
      {error && (
        <div className="px-5 pb-3 sm:px-6">
          <Alert>{error}</Alert>
        </div>
      )}
    </div>
  )
}
