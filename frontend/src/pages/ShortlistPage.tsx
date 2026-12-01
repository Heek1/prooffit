import { useEffect, useMemo, useState } from 'react'
import { Link, useLocation, useSearchParams } from 'react-router'
import { getAnalysis, type Analysis } from '../api.ts'
import { Notice, PageShell } from '../components/PageShell.tsx'
import { remember } from '../history.ts'
import { useLanguage } from '../i18n/language.ts'
import { parseIds, shortlistRow, sortShortlist, type ShortlistOrder, type ShortlistRow } from '../shortlist.ts'

const POLL_MS = 2500

type Loaded = { id: string; analysis: Analysis | null }

/** The vacancies one resume was compared with, ranked, filling in as each comparison finishes. */
export function ShortlistPage() {
  const { t } = useLanguage()
  const [params] = useSearchParams()
  const location = useLocation()
  const notice = (location.state as { notice?: string } | null)?.notice
  const ids = useMemo(() => parseIds(params.get('ids')), [params])
  const loaded = useAnalyses(ids)
  const [order, setOrder] = useState<ShortlistOrder>('score')

  const rows = sortShortlist(
    loaded.filter((item): item is { id: string; analysis: Analysis } => item.analysis !== null).map((item) => shortlistRow(item.analysis)),
    order,
  )
  const gone = loaded.filter((item) => item.analysis === null).length
  const running = rows.filter((row) => row.state === 'running').length

  return (
    <PageShell
      action={
        <Link to="/several" className="text-sm font-medium underline underline-offset-4 hover:decoration-2">
          {t.shortlist.newShortlist}
        </Link>
      }
    >
      <main className="mt-10">
        <h1 className="text-3xl leading-tight font-medium tracking-tight sm:text-4xl">{t.shortlist.title}</h1>
        <p className="mt-3 max-w-[64ch] text-ink-soft" role="status">
          {ids.length === 0
            ? t.shortlist.nothing
            : running > 0
              ? t.shortlist.running(rows.length - running, rows.length)
              : t.shortlist.ready}
        </p>

        {notice && (
          <div className="mt-6">
            <Notice>{t.shortlist.partly(notice)}</Notice>
          </div>
        )}
        {gone > 0 && (
          <div className="mt-6">
            <Notice>{t.shortlist.gone(gone)}</Notice>
          </div>
        )}

        {rows.length > 0 && <Table rows={rows} order={order} onOrder={setOrder} />}
      </main>
    </PageShell>
  )
}

function Table({ rows, order, onOrder }: { rows: ShortlistRow[]; order: ShortlistOrder; onOrder: (order: ShortlistOrder) => void }) {
  const { t } = useLanguage()
  return (
    <div className="mt-8 overflow-x-auto">
      <table className="w-full border-collapse text-left sm:min-w-[36rem]">
        <thead className="border-b border-ink text-sm text-ink-soft">
          <tr>
            <th scope="col" aria-sort={order === 'title' ? 'ascending' : 'none'} className="py-2 pr-4 font-medium">
              <SortButton active={order === 'title'} onClick={() => onOrder('title')}>{t.shortlist.vacancy}</SortButton>
            </th>
            <th scope="col" aria-sort={order === 'score' ? 'descending' : 'none'} className="py-2 pr-4 font-medium">
              <SortButton active={order === 'score'} onClick={() => onOrder('score')}>{t.shortlist.score}</SortButton>
            </th>
            <th scope="col" className="hidden py-2 pr-4 text-right font-medium sm:table-cell">{t.shortlist.proven}</th>
            <th scope="col" className="hidden py-2 text-right font-medium sm:table-cell">{t.shortlist.mustHaves}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.id} className="border-b border-rule">
              <th scope="row" className="py-3 pr-4 font-medium">
                <Link to={`/analyses/${row.id}`} className="underline underline-offset-4 hover:decoration-2">
                  {row.title}
                </Link>
                {/* On a phone the two count columns are folded in here. */}
                {row.state === 'done' && (
                  <span className="mt-1 block text-sm font-normal text-ink-soft sm:hidden">
                    {t.shortlist.phoneLine(row.proven, row.total, row.mustHavesMissing)}
                  </span>
                )}
              </th>
              <td className="w-[40%] py-3 pr-4">
                <Score row={row} />
              </td>
              <td className="hidden py-3 pr-4 text-right tabular-nums sm:table-cell">
                {row.state === 'done' ? t.shortlist.provenOf(row.proven, row.total) : ''}
              </td>
              <td className="hidden py-3 text-right tabular-nums sm:table-cell">{row.state === 'done' ? row.mustHavesMissing : ''}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function SortButton({ active, onClick, children }: { active: boolean; onClick: () => void; children: string }) {
  return (
    <button type="button" onClick={onClick} className={`cursor-pointer ${active ? 'text-ink underline underline-offset-4' : 'hover:text-ink'}`}>
      {children}
    </button>
  )
}

// The score as a number and a bar, so the ranking reads at a glance.
function Score({ row }: { row: ShortlistRow }) {
  const { t } = useLanguage()
  if (row.state === 'failed') return <span className="text-fail">{t.shortlist.failed}</span>
  if (row.score === null) return <span className="text-ink-soft">{t.shortlist.comparing}</span>
  return (
    <span className="flex items-center gap-3">
      <span className="w-8 text-right font-medium tabular-nums">{row.score}</span>
      <span className="h-2.5 grow rounded-full bg-desk" aria-hidden="true">
        <span className="block h-full rounded-full bg-ink" style={{ width: `${row.score}%` }} />
      </span>
    </span>
  )
}

/** Loads each comparison, and keeps asking for those still running. Null marks one that is gone. */
function useAnalyses(ids: string[]): Loaded[] {
  const [loaded, setLoaded] = useState<Loaded[]>([])

  useEffect(() => {
    let cancelled = false
    let timer: number | undefined
    const known = new Map<string, Analysis | null>()

    async function round() {
      const pending = ids.filter((id) => {
        const analysis = known.get(id)
        return analysis === undefined || (analysis !== null && analysis.status !== 'completed' && analysis.status !== 'failed')
      })
      await Promise.all(
        pending.map(async (id) => {
          try {
            const analysis = await getAnalysis(id)
            known.set(id, analysis)
            if (analysis.status === 'completed' && analysis.result) {
              remember({ id, title: analysis.vacancy.title, createdAt: analysis.createdAt, score: analysis.result.score })
            }
          } catch {
            known.set(id, null)
          }
        }),
      )
      if (cancelled) return
      setLoaded(ids.map((id) => ({ id, analysis: known.get(id) ?? null })))
      const stillRunning = ids.some((id) => {
        const analysis = known.get(id)
        return analysis && analysis.status !== 'completed' && analysis.status !== 'failed'
      })
      if (stillRunning) timer = window.setTimeout(() => void round(), POLL_MS)
    }

    void round()
    return () => {
      cancelled = true
      window.clearTimeout(timer)
    }
  }, [ids])

  return loaded
}
