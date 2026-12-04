import { useTranslation } from 'react-i18next'
import { Button } from '@/components/Button'
import { Wordmark } from '@/components/Wordmark'

type StatusPageProps = { kind: 'notFound' | 'crash' }

export function StatusPage({ kind }: StatusPageProps) {
  const { t } = useTranslation()

  return (
    <div className="flex min-h-dvh flex-col">
      <header className="bg-navy-900 px-5 py-3 text-white">
        <Wordmark className="text-lg" />
      </header>
      <main className="flex flex-1 items-center justify-center px-4 py-10">
        <section className="w-full max-w-md border border-rule bg-sheet px-6 py-7 sm:px-8">
          <h1 className="text-2xl font-extrabold [font-stretch:85%]">{t(`errors.${kind}Title`)}</h1>
          <p className="mt-2 text-sm text-ink-muted">{t(`errors.${kind}Body`)}</p>
          <div className="mt-6 flex flex-wrap gap-3">
            {kind === 'crash' && <Button onClick={() => window.location.reload()}>{t('errors.reload')}</Button>}
            <a
              href="/"
              className="inline-flex min-h-11 items-center border border-navy-900 px-5 text-sm font-semibold hover:bg-paper"
            >
              {t('errors.home')}
            </a>
          </div>
        </section>
      </main>
    </div>
  )
}
