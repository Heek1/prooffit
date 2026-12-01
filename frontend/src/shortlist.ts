import type { Analysis } from './api.ts'
import { countByStatus } from './report.ts'

/** One vacancy in a shortlist: how the resume fares against it, once that is known. */
export type ShortlistRow = {
  id: string
  title: string
  /** Null until the comparison has finished. */
  score: number | null
  proven: number
  total: number
  /** Must-haves with no evidence: what most often rules a vacancy out. */
  mustHavesMissing: number
  state: 'running' | 'done' | 'failed'
}

export type ShortlistOrder = 'score' | 'title'

export function shortlistRow(analysis: Analysis): ShortlistRow {
  const requirements = analysis.result?.requirements ?? []
  return {
    id: analysis.id,
    title: analysis.vacancy.title,
    score: analysis.status === 'completed' ? (analysis.result?.score ?? null) : null,
    proven: countByStatus(requirements).confirmed,
    total: requirements.length,
    mustHavesMissing: requirements.filter((r) => r.importance === 'mustHave' && r.status === 'missing').length,
    state: analysis.status === 'completed' ? 'done' : analysis.status === 'failed' ? 'failed' : 'running',
  }
}

/** Best score first, vacancies still running after the finished ones; or by title. */
export function sortShortlist(rows: ShortlistRow[], order: ShortlistOrder): ShortlistRow[] {
  const byTitle = (a: ShortlistRow, b: ShortlistRow) => a.title.localeCompare(b.title, 'en', { sensitivity: 'base' })
  return [...rows].sort((a, b) => {
    if (order === 'title') return byTitle(a, b)
    if (a.score === null || b.score === null) return a.score === null ? (b.score === null ? byTitle(a, b) : 1) : -1
    return b.score - a.score || byTitle(a, b)
  })
}

/** The ids of a shortlist, as they travel in its address. Anything that is not an id is dropped. */
export function parseIds(value: string | null): string[] {
  const ids = (value ?? '').split(',').map((id) => id.trim())
  return [...new Set(ids.filter((id) => /^[0-9a-f-]{36}$/i.test(id)))]
}
