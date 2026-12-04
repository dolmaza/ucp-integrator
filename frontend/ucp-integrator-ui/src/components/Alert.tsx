import { CircleAlert } from 'lucide-react'

export function Alert({ children }: { children: string }) {
  return (
    <div
      role="alert"
      className="flex items-start gap-2.5 border border-refused bg-refused-wash px-3.5 py-3 text-sm text-refused"
    >
      <CircleAlert aria-hidden className="mt-0.5 size-4 shrink-0" strokeWidth={2} />
      <p>{children}</p>
    </div>
  )
}
