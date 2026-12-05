import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Stamp } from '@/components/Stamp'
import { useDiscardDraft, usePublish, useRollBack, useStartDraft } from '../api/connectorQueries'
import { ConfirmButton } from '@/components/ConfirmButton'
import { PublishSummary } from './PublishSummary'
import { StageStrip, VersionStamp } from './VersionStamp'
import { useWorkspace } from './workspace'

/** The version being worked on: what it is, where it stands, and the one next step it allows. */
export function ConnectorHeader() {
  const { t, i18n } = useTranslation()
  const { connector, version, dirty, canEdit, editable, runs, search, go, act, testAll, testing, notice, error } =
    useWorkspace()
  const publish = usePublish()
  const discard = useDiscardDraft()
  const startDraft = useStartDraft()
  const rollBack = useRollBack()
  const busy = testing || [publish, discard, startDraft, rollBack].some((m) => m.isPending)
  const lastFull = runs.find((run) => run.kind === 'full')
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })

  return (
    <header className="border border-rule bg-sheet">
      <div className="flex flex-wrap items-start justify-between gap-x-6 gap-y-4 px-5 pt-5 pb-4 sm:px-6">
        <div className="flex min-w-0 flex-col gap-3">
          <h1 className="text-2xl font-extrabold text-balance [font-stretch:85%]">{connector.name}</h1>
          <label className="flex flex-wrap items-center gap-2 text-sm">
            <span className="font-semibold">{t('connector.header.version')}</span>
            <select
              value={version.number}
              disabled={dirty}
              aria-describedby={dirty ? 'version-locked' : undefined}
              onChange={(event) => go({ ...search, version: Number(event.target.value) })}
              className="min-h-11 border border-rule bg-sheet px-2.5 font-mono text-sm hover:border-navy-700 disabled:bg-paper"
            >
              {connector.versions.map((v) => (
                <option key={v.number} value={v.number}>
                  {t('connector.header.versionOption', {
                    number: v.number,
                    state: t(`connector.stamps.${v.isActive ? 'live' : v.status}`),
                  })}
                </option>
              ))}
            </select>
            {dirty && (
              <span id="version-locked" className="text-xs text-ink-muted">
                {t('connector.header.versionLocked')}
              </span>
            )}
          </label>
        </div>
        {dirty ? (
          <Stamp tone="void">{t('connector.stamps.unsaved')}</Stamp>
        ) : (
          <VersionStamp status={version.status} isActive={version.isActive} hasProblems={version.problems.length > 0} />
        )}
      </div>

      <div className="flex flex-col gap-4 px-5 pb-5 sm:px-6">
        <StageStrip status={version.status} />
        <p className="text-sm text-pretty text-ink-muted">
          {lastFull
            ? t(lastFull.passed ? 'connector.header.lastRunPassed' : 'connector.header.lastRunFailed', {
                when: dates.format(new Date(lastFull.finishedAt)),
              })
            : t('connector.header.neverTested')}
          {lastFull && lastFull.definitionRevision !== version.definitionRevision && (
            <> {t('connector.header.changedSince')}</>
          )}
          {version.basedOn !== null && <> {t('connector.header.basedOn', { number: version.basedOn })}</>}
        </p>
        {version.missingSecrets.length > 0 && (
          <p className="border border-pending bg-pending-wash px-3.5 py-3 text-sm text-pending">
            {t('connector.header.missingSecrets', { names: version.missingSecrets.join(', ') })}{' '}
            <Link to="/connector" search={{ ...search, tab: 'connection' }} className="font-semibold underline">
              {t('connector.header.storeCredential')}
            </Link>
          </p>
        )}
      </div>

      {canEdit && (
        <>
          <div aria-hidden className="border-t-2 border-dashed border-rule" />
          <div className="flex flex-wrap items-start gap-2 px-5 py-4 sm:px-6">
            {editable ? (
              <>
                {dirty ? (
                  <p className="py-3 text-sm text-pretty text-ink-muted">{t('connector.header.unsavedHint')}</p>
                ) : (
                  <>
                    <Button
                      variant={version.status === 'tested' ? 'secondary' : 'primary'}
                      disabled={busy}
                      onClick={() => void testAll()}
                    >
                      {testing ? t('connector.header.testing') : t('connector.header.testAll')}
                    </Button>
                    {version.status === 'tested' && (
                      <ConfirmButton
                        variant="primary"
                        disabled={busy}
                        label={t('connector.header.publish')}
                        question={t('connector.header.publishQuestion', { number: version.number })}
                        confirmLabel={t('connector.header.publishConfirm')}
                        detail={<PublishSummary />}
                        onConfirm={() =>
                          act(
                            () => publish.mutateAsync(version.number),
                            t('connector.header.published', { number: version.number }),
                          )
                        }
                      />
                    )}
                  </>
                )}
                <ConfirmButton
                  variant="quiet"
                  tone="danger"
                  className="ml-auto"
                  disabled={busy}
                  label={t('connector.header.discard')}
                  question={t('connector.header.discardQuestion', { number: version.number })}
                  confirmLabel={t('connector.header.discardConfirm')}
                  onConfirm={() =>
                    act(async () => {
                      await discard.mutateAsync(version.number)
                      go({ ...search, version: undefined })
                    })
                  }
                />
              </>
            ) : (
              <>
                {connector.openDraftVersion === null ? (
                  <Button
                    disabled={busy}
                    onClick={() =>
                      act(async () => {
                        await startDraft.mutateAsync(version.number)
                        go({ ...search, version: undefined })
                      })
                    }
                  >
                    {t('connector.header.startDraft', { number: version.number })}
                  </Button>
                ) : (
                  <Link
                    to="/connector"
                    search={{ ...search, version: connector.openDraftVersion }}
                    className="inline-flex min-h-11 items-center border border-navy-900 px-5 text-sm font-semibold hover:bg-paper"
                  >
                    {t('connector.header.openDraft', { number: connector.openDraftVersion })}
                  </Link>
                )}
                {!version.isActive && (
                  <ConfirmButton
                    disabled={busy}
                    label={t('connector.header.rollBack', { number: version.number })}
                    question={t('connector.header.rollBackQuestion', { number: version.number })}
                    confirmLabel={t('connector.header.rollBackConfirm')}
                    onConfirm={() =>
                      act(
                        () => rollBack.mutateAsync(version.number),
                        t('connector.header.rolledBack', { number: version.number }),
                      )
                    }
                  />
                )}
              </>
            )}
          </div>
        </>
      )}

      {error && (
        <div className="px-5 pb-5 sm:px-6">
          <Alert>{error}</Alert>
        </div>
      )}
      <p role="status" className="px-5 text-sm font-semibold empty:hidden sm:px-6 [&:not(:empty)]:pb-5">
        {testing ? t('connector.header.testingDetail') : (notice ?? '')}
      </p>
    </header>
  )
}
