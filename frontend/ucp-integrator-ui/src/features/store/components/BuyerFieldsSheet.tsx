import { useTranslation } from 'react-i18next'
import { Sheet } from '@/components/Sheet'
import type { BuyerFields, ContactRequirement } from '../api/storeApi'

const contacts: readonly ContactRequirement[] = ['emailOrPhone', 'email', 'phone', 'emailAndPhone']
const extras = ['fullName', 'personalId', 'district', 'landmark'] as const

type BuyerFieldsSheetProps = {
  value: BuyerFields
  onChange: (value: BuyerFields) => void
  readOnly: boolean
}

/**
 * What a checkout needs from the buyer before it can be completed. Each requirement says what an agent
 * that cannot supply the field will do, because that is the cost of asking for it.
 */
export function BuyerFieldsSheet({ value, onChange, readOnly }: BuyerFieldsSheetProps) {
  const { t } = useTranslation()

  return (
    <Sheet title={t('store.buyer.title')} intro={t('store.buyer.intro')}>
      <div className="flex flex-col gap-6 px-5 py-5 sm:px-6">
        <fieldset className="flex flex-col gap-2" disabled={readOnly}>
          <legend className="mb-1.5 text-sm font-semibold">{t('store.buyer.contact')}</legend>
          <div className="grid gap-2 md:grid-cols-2">
            {contacts.map((contact) => (
              <label
                key={contact}
                className={`grid grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1 border px-4 py-3.5 transition-colors duration-150 ${
                  value.contact === contact ? 'border-navy-900 bg-paper' : 'border-rule'
                } ${readOnly ? '' : 'cursor-pointer hover:border-navy-700'}`}
              >
                <input
                  type="radio"
                  name="contact"
                  value={contact}
                  checked={value.contact === contact}
                  onChange={() => onChange({ ...value, contact })}
                  className="mt-1 size-4 shrink-0"
                />
                <span className="text-sm font-semibold">{t(`store.buyer.contacts.${contact}`)}</span>
                <span className="col-start-2 text-sm text-pretty text-ink-muted">
                  {t(`store.buyer.contacts.${contact}Detail`)}
                </span>
              </label>
            ))}
          </div>
        </fieldset>

        <fieldset className="flex flex-col" disabled={readOnly}>
          <legend className="mb-1.5 text-sm font-semibold">{t('store.buyer.also')}</legend>
          <ul className="border-t border-rule-soft">
            {extras.map((field) => (
              <li key={field} className="border-b border-rule-soft">
                <label
                  className={`grid grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1 py-3.5 ${readOnly ? '' : 'cursor-pointer'}`}
                >
                  <input
                    type="checkbox"
                    checked={value[field]}
                    onChange={(event) => onChange({ ...value, [field]: event.target.checked })}
                    className="mt-0.5 size-4 shrink-0"
                  />
                  <span className="text-sm font-semibold">{t(`store.buyer.fields.${field}`)}</span>
                  <span className="col-start-2 max-w-[70ch] text-sm text-pretty text-ink-muted">
                    {t(`store.buyer.fields.${field}Detail`)}
                  </span>
                </label>
              </li>
            ))}
          </ul>
        </fieldset>
      </div>
    </Sheet>
  )
}
