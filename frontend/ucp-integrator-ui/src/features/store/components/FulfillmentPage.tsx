import { Plus } from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Sheet } from '@/components/Sheet'
import { Stamp, type StampTone } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import { useCurrentAdmin } from '@/features/auth'
import type { RateKind, ShippingRules } from '../api/storeApi'
import { useSaveShippingRules, useShippingRules } from '../api/storeQueries'
import { canManageStore, isStale, saveErrorKey } from '../model/errors'
import { blankRate, checkRates, maxRates, ratesChanged, toDraft, toRates, type RateDraft } from '../model/rates'
import { PageHeading, ReadOnlyNote } from '@/components/PageHeading'
import { RateLine } from './RateLine'
import { SaveBar } from './SaveBar'

export function FulfillmentPage() {
  const { t } = useTranslation()
  const rules = useShippingRules()

  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-8">
      <PageHeading title={t('store.shipping.pageTitle')} lede={t('store.shipping.lede')} />
      {rules.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('store.loading')}
        </p>
      ) : rules.isError ? (
        <Alert>{t('store.errors.load')}</Alert>
      ) : (
        <RulesForm key={rules.data.revision} saved={rules.data} onReload={() => void rules.refetch()} />
      )}
    </div>
  )
}

type Draft = { currency: string; rates: RateDraft[] }

function RulesForm({ saved, onReload }: { saved: ShippingRules; onReload: () => void }) {
  const { t } = useTranslation()
  const admin = useCurrentAdmin()
  const canEdit = canManageStore(admin.data?.roles ?? [])
  const save = useSaveShippingRules()
  const [initial] = useState<Draft>(() => ({ currency: saved.currency, rates: saved.rates.map(toDraft) }))
  const [draft, setDraft] = useState<Draft>(initial)
  const [checked, setChecked] = useState(false)
  const quotedByConnector = saved.connectorQuotesFulfillment === true
  const currency = draft.currency.trim().toUpperCase()
  const currencyValid = /^[A-Z]{3}$/.test(currency)
  const dirty = currency !== saved.currency || ratesChanged(draft.rates, saved.rates)
  const problems = checked ? checkRates(draft.rates) : {}

  const edit = (next: Draft) => {
    save.reset()
    setDraft(next)
  }
  const revert = () => {
    save.reset()
    setChecked(false)
    setDraft(initial)
  }
  const add = (kind: RateKind) => {
    const rate = blankRate(kind, draft.rates)
    edit({ ...draft, rates: [...draft.rates, rate] })
    requestAnimationFrame(() => document.getElementById(`rate-${rate.key}`)?.querySelector('input')?.focus())
  }
  const submit = () => {
    setChecked(true)
    if (!currencyValid || Object.keys(checkRates(draft.rates)).length > 0) {
      requestAnimationFrame(() => document.querySelector<HTMLInputElement>('[aria-invalid="true"]')?.focus())
      return
    }
    save.mutate({ revision: saved.revision, currency, rates: toRates(draft.rates) })
  }

  const state: { tone: StampTone; stamp: string; detail: string } = quotedByConnector
    ? { tone: 'void', stamp: 'standby', detail: 'standbyDetail' }
    : saved.rates.length === 0
      ? { tone: 'pending', stamp: 'noOptions', detail: 'noOptionsDetail' }
      : { tone: 'cleared', stamp: 'inUse', detail: 'inUseDetail' }

  return (
    <>
      {!canEdit && <ReadOnlyNote>{t('store.readOnly')}</ReadOnlyNote>}

      <section aria-labelledby="quoting-title" className="border border-rule bg-sheet">
        <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-3 px-5 py-4 sm:px-6">
          <div className="min-w-0">
            <h2 id="quoting-title" className="text-base font-bold">
              {t('store.shipping.quoting')}
            </h2>
            <p className="mt-1 max-w-[70ch] text-sm text-pretty text-ink-muted">
              {t(`store.shipping.${state.detail}`)}
            </p>
          </div>
          <Stamp tone={state.tone}>{t(`store.stamps.${state.stamp}`)}</Stamp>
        </div>
      </section>

      <Sheet
        title={t('store.shipping.rules')}
        intro={t('store.shipping.rulesIntro')}
        actions={
          <TextField
            label={t('store.shipping.currency')}
            value={draft.currency}
            readOnly={!canEdit}
            maxLength={3}
            spellCheck={false}
            autoComplete="off"
            error={checked && !currencyValid ? t('store.settings.problems.currency') : undefined}
            onChange={(event) => edit({ ...draft, currency: event.target.value })}
            className="w-28 [&_input]:font-mono [&_input]:uppercase"
          />
        }
      >
        {draft.rates.length === 0 ? (
          <p className="px-5 py-6 text-sm text-pretty text-ink-muted sm:px-6">{t('store.shipping.empty')}</p>
        ) : (
          <ol aria-label={t('store.shipping.rules')}>
            {draft.rates.map((rate, index) => (
              <RateLine
                key={rate.key}
                id={`rate-${rate.key}`}
                number={index + 1}
                rate={rate}
                currency={currencyValid ? currency : saved.currency}
                problems={problems[rate.key] ?? {}}
                readOnly={!canEdit}
                onChange={(next) =>
                  edit({ ...draft, rates: draft.rates.map((other) => (other.key === rate.key ? next : other)) })
                }
                onRemove={() => edit({ ...draft, rates: draft.rates.filter((other) => other.key !== rate.key) })}
              />
            ))}
          </ol>
        )}
        {canEdit && (
          <div className="flex flex-wrap items-center gap-x-6 gap-y-1 border-t-2 border-dashed border-rule px-5 py-2 sm:px-6">
            {(['delivery', 'pickup'] as const).map((kind) => (
              <button
                key={kind}
                type="button"
                disabled={draft.rates.length >= maxRates}
                onClick={() => add(kind)}
                className="inline-flex min-h-11 items-center gap-1.5 text-sm font-semibold underline decoration-rule hover:decoration-ink disabled:text-ink-muted disabled:no-underline"
              >
                <Plus aria-hidden className="size-4" strokeWidth={2} />
                {t(`store.shipping.add.${kind}`)}
              </button>
            ))}
            {draft.rates.length >= maxRates && (
              <span className="text-sm text-ink-muted">{t('store.shipping.atLimit', { count: maxRates })}</span>
            )}
          </div>
        )}
      </Sheet>

      {dirty && (
        <SaveBar
          subject={t('store.shipping.subject')}
          saving={save.isPending}
          stale={isStale(save.error)}
          error={save.error ? t(saveErrorKey(save.error)) : null}
          onSave={submit}
          onRevert={revert}
          onReload={() => {
            revert()
            onReload()
          }}
        />
      )}
    </>
  )
}
