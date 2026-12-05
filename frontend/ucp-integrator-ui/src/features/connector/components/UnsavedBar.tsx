import { useBlocker } from '@tanstack/react-router'
import { useEffect } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { useSaveDraft } from '../api/connectorQueries'
import { useWorkspace } from './workspace'

/**
 * Edits are held in the page until saved. While there are any, this bar rides the bottom of the
 * viewport wherever the engineer is editing, and leaving the connector asks before dropping them.
 * Moving between tabs and operations keeps them, so only leaving the page or the version is blocked.
 */
export function UnsavedBar() {
  const { t } = useTranslation()
  const { version, definition, clearEdits, act, testAll, testing, error } = useWorkspace()
  const save = useSaveDraft()
  const busy = save.isPending || testing

  const blocker = useBlocker({
    shouldBlockFn: ({ next }) => {
      if (next.pathname !== '/connector') return true
      const nextVersion = (next.search as { version?: number }).version
      return nextVersion !== undefined && nextVersion !== version.number
    },
    enableBeforeUnload: true,
    withResolver: true,
  })

  useEffect(() => {
    if (blocker.status === 'blocked') document.getElementById('unsaved-leave')?.focus()
  }, [blocker.status])

  const saveNow = () =>
    act(async () => {
      await save.mutateAsync({ number: version.number, revision: version.definitionRevision, definition })
      clearEdits()
    }, t('connector.header.saved'))

  return (
    <div
      role="region"
      aria-label={t('connector.unsaved.label')}
      className="sticky bottom-0 z-20 -mt-2 border border-navy-900 bg-sheet shadow-[0_-12px_32px_-8px_rgb(20_31_58/0.28)]"
    >
      {blocker.status === 'blocked' ? (
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 px-5 py-3 sm:px-6">
          <p className="mr-auto text-sm font-semibold text-pretty">{t('connector.unsaved.leaveQuestion')}</p>
          <Button id="unsaved-leave" variant="danger" onClick={blocker.proceed}>
            {t('connector.unsaved.leave')}
          </Button>
          <Button variant="secondary" onClick={blocker.reset}>
            {t('connector.unsaved.stay')}
          </Button>
        </div>
      ) : (
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 px-5 py-3 sm:px-6">
          <p className="mr-auto text-sm text-pretty">
            <span className="font-semibold">{t('connector.unsaved.title')}</span>{' '}
            <span className="text-ink-muted">{t('connector.unsaved.detail', { number: version.number })}</span>
          </p>
          <div className="flex flex-wrap items-center gap-2">
            <Button disabled={busy} onClick={() => void saveNow()}>
              {save.isPending ? t('connector.header.saving') : t('connector.header.save')}
            </Button>
            <Button
              variant="secondary"
              disabled={busy}
              onClick={async () => {
                if (await saveNow()) await testAll()
              }}
            >
              {testing ? t('connector.header.testing') : t('connector.header.saveAndTest')}
            </Button>
            <Button variant="quiet" disabled={busy} onClick={clearEdits}>
              {t('connector.header.revert')}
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
