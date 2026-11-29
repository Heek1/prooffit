import { describe, expect, it } from 'vitest'
import { parseIds, shortlistRow, sortShortlist } from './shortlist.ts'
import { analysis } from './test/analysis.ts'
import type { RequirementMatch } from './api.ts'

const ID = (n: number) => `00000000-0000-0000-0000-00000000000${n}`

// Kept here rather than imported from test/dom.ts, which needs a DOM this suite runs without.
const requirement = (overrides: Partial<RequirementMatch>): RequirementMatch => ({
  id: 'R1', text: 'Docker', importance: 'mustHave', vacancyLine: 1, status: 'confirmed', reason: '', resumeLines: [], gitHubFacts: [], ...overrides,
})

describe('a shortlist', () => {
  it('counts what is proven and the must-haves left without evidence', () => {
    const row = shortlistRow(
      analysis(ID(1), 'Backend', {
        score: 70,
        requirements: [
          requirement({ id: 'R1', status: 'confirmed' }),
          requirement({ id: 'R2', status: 'missing' }),
          requirement({ id: 'R3', status: 'missing', importance: 'niceToHave' }),
          requirement({ id: 'R4', status: 'partial' }),
        ],
      }),
    )

    expect(row).toEqual({ id: ID(1), title: 'Backend', score: 70, proven: 1, total: 4, mustHavesMissing: 1, state: 'done' })
  })

  it('has no score for a comparison still running or failed', () => {
    expect(shortlistRow(analysis(ID(1), 'A', { status: 'running' }))).toMatchObject({ score: null, state: 'running' })
    expect(shortlistRow(analysis(ID(2), 'B', { status: 'failed' }))).toMatchObject({ score: null, state: 'failed' })
  })

  it('ranks by score, best first, with unfinished ones last; or by title', () => {
    const rows = [
      shortlistRow(analysis(ID(1), 'Data engineer', { score: 40 })),
      shortlistRow(analysis(ID(2), 'backend', { status: 'running' })),
      shortlistRow(analysis(ID(3), 'Frontend', { score: 80 })),
      shortlistRow(analysis(ID(4), 'DevOps', { score: 40 })),
    ]

    expect(sortShortlist(rows, 'score').map((r) => r.title)).toEqual(['Frontend', 'Data engineer', 'DevOps', 'backend'])
    expect(sortShortlist(rows, 'title').map((r) => r.title)).toEqual(['backend', 'Data engineer', 'DevOps', 'Frontend'])
  })

  it('reads ids from its address, dropping anything else and repeats', () => {
    expect(parseIds(`${ID(1)}, ${ID(2)},not-an-id,${ID(1)}`)).toEqual([ID(1), ID(2)])
    expect(parseIds(null)).toEqual([])
  })
})
