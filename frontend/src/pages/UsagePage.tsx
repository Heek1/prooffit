import { useEffect, useState } from 'react'
import { ApiError, getUsage, type Usage, type UsageFigures } from '../api.ts'
import { Notice, PageShell } from '../components/PageShell.tsx'

const WINDOWS = [1, 7, 30] as const

const PURPOSE_LABEL: Record<string, string> = {
  extract: 'Reading requirements',
  match: 'Matching evidence',
}

/** What the model engine did over recent days: how often it was asked, failed, fell back, and at what cost. */
export function UsagePage() {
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
        setError(failure instanceof ApiError ? failure.messages.join(' ') : 'The figures could not be loaded.')
      })
    return () => {
      current = false
    }
  }, [days])

  return (
    <PageShell>
      <main className="mt-10">
        <h1 className="text-3xl leading-tight font-medium tracking-tight">Model usage</h1>
        <p className="mt-3 max-w-[70ch] text-ink-soft">
          Every call the model engine made: what it was for, whether it answered, and what it took. Nothing from a
          resume or a vacancy is kept here, and each record is deleted after 30 days.
        </p>

        <div role="group" aria-label="Period" className="mt-6 flex flex-wrap gap-2">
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
              {window === 1 ? 'Last day' : `Last ${window} days`}
            </button>
          ))}
        </div>

        <div className="mt-8">
          {error ? (
            <Notice>{error}</Notice>
          ) : !usage ? (
            <p className="text-ink-soft">Loading…</p>
          ) : usage.total.calls === 0 ? (
            <Notice>
              No model calls in this period. The model engine runs only when a model is configured; otherwise the
              keyword engine produces every report.
            </Notice>
          ) : (
            <Figures usage={usage} />
          )}
        </div>
      </main>
    </PageShell>
  )
}

function Figures({ usage }: { usage: Usage }) {
  const { total } = usage
  return (
    <>
      <dl className="grid grid-cols-2 gap-px overflow-hidden rounded-sm border border-rule bg-rule sm:grid-cols-3 lg:grid-cols-6">
        <Stat label="Calls" value={count(total.calls)} />
        <Stat label="Failed" value={count(total.failed)} detail={`${share(total.failed, total.calls)} of calls`} />
        <Stat label="Fallbacks" value={count(total.fellBack)} detail="answered by the next model" />
        <Stat label="Tokens" value={count(total.inputTokens + total.outputTokens)} detail={`${count(total.outputTokens)} written`} />
        <Stat label="Median time" value={seconds(total.medianMs)} detail={`95% within ${seconds(total.p95Ms)}`} />
        <Stat
          label="Estimated cost"
          value={cost(total.estimatedCost)}
          detail={total.estimatedCost === null ? 'a model has no price set' : undefined}
        />
      </dl>

      <h2 className="mt-10 font-semibold">By model</h2>
      <FiguresTable rows={usage.models.map((row) => ({ name: row.model, figures: row.figures }))} first="Model" />

      <h2 className="mt-10 font-semibold">By purpose</h2>
      <FiguresTable
        rows={usage.purposes.map((row) => ({ name: PURPOSE_LABEL[row.purpose] ?? row.purpose, figures: row.figures }))}
        first="Purpose"
      />

      <h2 className="mt-10 font-semibold">By day</h2>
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
  return (
    <div className="mt-3 overflow-x-auto">
      <table className="w-full min-w-[40rem] border-collapse text-left text-sm">
        <thead className="border-b border-ink text-ink-soft">
          <tr>
            <th scope="col" className="py-2 pr-4 font-medium">{first}</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">Calls</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">Failed</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">Fallbacks</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">Tokens read / written</th>
            <th scope="col" className="py-2 pr-4 text-right font-medium">Median / 95%</th>
            <th scope="col" className="py-2 text-right font-medium">Cost</th>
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
                {seconds(figures.medianMs)} / {seconds(figures.p95Ms)}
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
            {count(day.calls)} calls
            {day.failed > 0 && <span className="text-ink-soft">, {count(day.failed)} failed</span>}
          </span>
        </li>
      ))}
    </ul>
  )
}

const count = (value: number) => value.toLocaleString('en')

const share = (part: number, whole: number) => (whole === 0 ? '0%' : `${Math.round((part / whole) * 100)}%`)

const seconds = (ms: number) => (ms < 1000 ? `${ms} ms` : `${(ms / 1000).toFixed(1)} s`)

const cost = (dollars: number | null) =>
  dollars === null ? '—' : dollars > 0 && dollars < 0.01 ? '< $0.01' : `$${dollars.toFixed(2)}`
