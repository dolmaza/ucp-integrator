/** Amounts are edited in major units ("12.50") and stored in minor units (1250); every supported currency has two decimals. */
const major = /^\d{1,9}(?:[.,]\d{1,2})?$/

/** Minor units for a typed amount, or null when it is not a non-negative amount with at most two decimals. */
export function toMinor(text: string): number | null {
  const trimmed = text.trim()
  if (!major.test(trimmed)) return null
  const [whole = '0', fraction = ''] = trimmed.replace(',', '.').split('.')
  return Number(whole) * 100 + Number(fraction.padEnd(2, '0'))
}

export function toMajor(minor: number): string {
  const whole = Math.trunc(minor / 100)
  const cents = String(minor % 100).padStart(2, '0')
  return `${whole}.${cents}`
}

export function formatMoney(minor: number, currency: string, language: string): string {
  try {
    return new Intl.NumberFormat(language, { style: 'currency', currency, minimumFractionDigits: 2 }).format(
      minor / 100,
    )
  } catch {
    return `${toMajor(minor)} ${currency}`
  }
}
