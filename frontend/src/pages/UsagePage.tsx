import { useEffect, useState } from 'react'
import { ApiError, getUsage, type Usage, type UsageFigures } from '../api.ts'
import { Notice, PageShell } from '../components/PageShell.tsx'
import { useLanguage } from '../i18n/language.ts'
import type { Messages } from '../i18n/messages.ts'

const WINDOWS = [1, 7, 30] as const

/** What the model engine did over recent days: how often it was asked, failed, fell back, and at what cost. */
export function UsagePage() {
  const { t } = useLanguage()
  const [days, setDays] = useState<number>(7)
  const [usage, setUsage] = useState<Usage | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let current = true
    getUsage(days)
      .then((loaded) => {
        if (current) setUsage(loaded)
      })
      .catch((failure: unknown) => {
        if (!current) return
        // An empty message stands for one the page words itself.
        setError(failure instanceof ApiError ? failure.messages.join(' ') : '')
      })
    return () => {
      current = false
    }
  }, [days])

  return (
    <PageShell>
      <main className="mt-10">
        <h1 className="text-3xl leading-tight font-medium tracking-tight">{t.usage.title}</h1>
        <p className="mt-3 max-w-[70ch] text-ink-soft">
          {t.usage.intro}
        </p>

        <div role="group" aria-label={t.usage.period} className="mt-6 flex flex-wrap gap-2">
          {WINDOWS.map((window) => (
            <button
              key={window}
              type="button"
              aria-pressed={days === window}
              onClick={() => {
                setError(null)
                setDays(window)
              }}
              className={`cursor-pointer rounded-sm border px-3 py-1.5 text-sm font-medium ${
                days === window ? 'border-ink bg-marker' : 'border-field hover:border-ink'
              }`}
            >
              {t.usage.window(window)}
            </button>
          ))}
        </div>

        <div className="mt-8">
          {error !== null ? (
            <Notice>{error || t.usage.failed}</Notice>
          ) : !usage ? (
            <p className="text-ink-soft">{t.usage.loading}</p>
          ) : usage.total.calls === 0 ? (
            <Notice>{t.usage.empty}</Notice>
          ) : (
            <Figures usage={usage} />
          )}
        </div>
      </main>
    </PageShell>
  )
}

function Figures({ usage }: { usage: Usage }) {
  const { t } = useLanguage()
  const { total } = usage
  const count = (value: number) => value.toLocaleString(t.locale)
  return (
    <>
      <dl className="grid grid-cols-2 gap-px overflow-hidden rounded-sm border border-rule bg-rule sm:grid-cols-3 lg:grid-cols-6">
        <Stat label={t.usage.calls} value={count(total.calls)} />
        <Stat label={t.usage.failedLabel} value={count(total.failed)} detail={t.usage.ofCalls(share(total.failed, total.calls))} />
        <Stat label={t.usage.fallbacks} value={count(total.fellBack)} detail={t.usage.fallbacksHint} />
        <Stat label={t.usage.tokens} value={count(total.inputTokens + total.outputTokens)} detail={t.usage.written(count(total.outputTokens))} />
        <Stat label={t.usage.median} value={time(total.medianMs, t)} detail={t.usage.within(time(total.p95Ms, t))} />
        <Stat
          label={t.usage.cost}
          value={cost(total.estimatedCost)}
          detail={total.estimatedCost === null ? t.usage.noPrice : undefined}
        />
      </dl>

      <h2 className="mt-10 font-semibold">{t.usage.byModel}</h2>
      <FiguresTable rows={usage.models.map((row) => ({ name: row.model, figures: row.figures }))} first={t.usage.model} />

      <h2 className="mt-10 font-semibold">{t.usage.byPurpose}</h2>
      <FiguresTable
        rows={usage.purposes.map((row) => ({ name: t.usage.purposes[row.purpose] ?? row.purpose, figures: row.figures }))}
        first={t.usage.purpose}
      />

      <h2 className="mt-10 font-semibold">{t.usage.byDay}</h2>
      <Days usage={usage} />
    </>
  )
}

function Stat({ label, value, detail }: { label: string; value: string; detail?: string }) {
  return (
    <div className="bg-sheet px-4 py-3">
      <dt className="text-sm text-ink-soft">{label}</dt>
      <dd className="mt-1 text-2xl font-medium tabular-nums">{value}</dd>
      {detail && <dd className="text-sm text-ink-soft">{detail}</dd>}
    </div>
  )
}

function FiguresTable({ rows, first }: { rows: { name: string; figures: UsageFigures }[]; first: string }) {
  const { t } = useLanguage()
  const count = (value: number) => value.toLocaleString(t.locale)
  return (
    <div className="mt-3 overflow-x-auto">
      <table className="w-full min-w-[40rem] border-collapse text-left text-sm">
        <thead className="border-b border-ink text-ink-soft">
          <tr>
            <th scope="col" className="py-2 pr-4 font-medium">{first}</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">{t.usage.calls}</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">{t.usage.failedLabel}</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">{t.usage.fallbacks}</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">{t.usage.tokensColumn}</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">{t.usage.timeColumn}</th>
            <th scope="col" className="py-2 text-right font-medium">{t.usage.costColumn}</th>
          </tr>
        </thead>
        <tbody className="tabular-nums">
          {rows.map(({ name, figures }) => (
            <tr key={name} className="border-b border-rule">
              <th scope="row" className="py-2 pr-4 font-medium">{name}</th>
              <td className="py-2 pr-4 text-right">{count(figures.calls)}</td>
              <td className="py-2 pr-4 text-right">
                {count(figures.failed)} <span className="text-ink-soft">({share(figures.failed, figures.calls)})</span>
              </td>
              <td className="py-2 pr-4 text-right">{count(figures.fellBack)}</td>
              <td className="py-2 pr-4 text-right">
                {count(figures.inputTokens)} / {count(figures.outputTokens)}
              </td>
              <td className="py-2 pr-4 text-right">
                {time(figures.medianMs, t)} / {time(figures.p95Ms, t)}
              </td>
              <td className="py-2 text-right">{cost(figures.estimatedCost)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

// A bar per day, answered calls in marker and failed ones in the failure colour, with the
// numbers beside it so nothing depends on reading the bar.
function Days({ usage }: { usage: Usage }) {
  const { t } = useLanguage()
  const count = (value: number) => value.toLocaleString(t.locale)
  const most = Math.max(...usage.byDay.map((day) => day.calls))
  return (
    <ul className="mt-3 space-y-1.5 text-sm">
      {usage.byDay.map((day) => (
        <li key={day.date} className="grid grid-cols-[6.5rem_minmax(0,1fr)_8rem] items-center gap-3">
          <span className="text-ink-soft tabular-nums">{day.date}</span>
          <span className="flex h-3" aria-hidden="true">
            <span className="bg-marker-deep" style={{ width: `${((day.calls - day.failed) / most) * 100}%` }} />
            <span className="bg-fail" style={{ width: `${(day.failed / most) * 100}%` }} />
          </span>
          <span className="tabular-nums">
            {t.usage.dayCalls(day.calls, count(day.calls))}
            {day.failed > 0 && <span className="text-ink-soft">{t.usage.dayFailed(count(day.failed))}</span>}
          </span>
        </li>
      ))}
    </ul>
  )
}

const share = (part: number, whole: number) => (whole === 0 ? '0%' : `${Math.round((part / whole) * 100)}%`)

// A time in the interface's units and number format: 420 ms, 2.6 s; 420 мс, 2,6 с.
const time = (ms: number, t: Messages) =>
  ms < 1000
    ? t.usage.milliseconds(ms.toLocaleString(t.locale))
    : t.usage.seconds((ms / 1000).toLocaleString(t.locale, { minimumFractionDigits: 1, maximumFractionDigits: 1 }))

const cost = (dollars: number | null) =>
  dollars === null ? '—' : dollars > 0 && dollars < 0.01 ? '< $0.01' : `$${dollars.toFixed(2)}`
