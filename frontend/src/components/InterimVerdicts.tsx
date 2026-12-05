import type { InterimResult } from '../api.ts'
import { useLanguage } from '../i18n/language.ts'

/**
 * The requirements as matching works through them: those judged so far with their verdict,
 * already checked against the resume, and the rest waiting their turn.
 */
export function InterimVerdicts({ interim }: { interim: InterimResult }) {
  const { t } = useLanguage()
  const rows = [
    ...interim.judged.map((match) => ({ id: match.id, text: match.text, mark: `mark-${match.status}`, label: t.status[match.status] })),
    ...interim.pending.map((pending) => ({ id: pending.id, text: pending.text, mark: 'mark-pending', label: t.report.waiting })),
  ]

  return (
    <section aria-labelledby="interim-title" className="mt-8">
      <h2 id="interim-title" className="font-semibold">
        {t.report.soFar}
      </h2>
      <ul className="mt-2 divide-y divide-rule border-y border-rule" aria-live="polite">
        {rows.map((row) => (
          <li key={row.id} className="flex items-baseline gap-3 py-2.5">
            <span className={`mark translate-y-0.5 ${row.mark}`} aria-hidden="true" />
            <span className="flex-1 font-medium">{row.text}</span>
            <span className="shrink-0 text-sm text-ink-soft">{row.label}</span>
          </li>
        ))}
      </ul>
    </section>
  )
}
