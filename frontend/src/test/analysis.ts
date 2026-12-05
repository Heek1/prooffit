import type { Analysis, RequirementMatch } from '../api.ts'

/** A comparison as the API returns it, finished unless told otherwise. */
export function analysis(
  id: string,
  title: string,
  options: { score?: number; status?: Analysis['status']; requirements?: RequirementMatch[] } = {},
): Analysis {
  const status = options.status ?? 'completed'
  return {
    id,
    gitHubLogin: null,
    status,
    stage: status === 'completed' ? 'done' : 'matching',
    engine: 'keyword',
    error: null,
    createdAt: '2026-11-30T09:00:00Z',
    completedAt: null,
    expiresAt: '2026-12-01T09:00:00Z',
    requirementsEdited: false,
    interim: null,
    resume: { id: 'r1', fileName: 'cv.pdf', pageCount: 1, text: 'Backend developer', uploadedAt: '', ignoredCharacters: 0 },
    vacancy: { id: `v-${id}`, title, text: 'A vacancy', createdAt: '' },
    result:
      status === 'completed'
        ? { score: options.score ?? 50, requirements: options.requirements ?? [], gitHub: null, gitHubNote: null, engineNote: null, usage: null }
        : null,
  }
}
