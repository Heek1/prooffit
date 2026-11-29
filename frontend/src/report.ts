import type { Analysis, AnalysisResult, AnalysisStage, GitHubRepository, MatchStatus, RequirementMatch } from './api.ts'

/** What each verdict is called in the interface. */
export const STATUS_LABEL: Record<MatchStatus, string> = {
  confirmed: 'Proven',
  partial: 'Partly proven',
  missing: 'No evidence',
}

export type StatusCounts = Record<MatchStatus, number>

const MAX_LINES_QUOTED = 2

/**
 * The report as plain text, to paste into an email or a note: each requirement under its
 * verdict with the reason and the evidence quoted, and a link back to the full report.
 */
export function reportSummary(analysis: Analysis & { result: AnalysisResult }, url: string): string {
  const { result } = analysis
  const lines = analysis.resume.text.split('\n')
  const out = [
    `ProofFit report: ${analysis.vacancy.title}`,
    `${headline(result.requirements)}. Score ${result.score} out of 100, with must-haves counting double.`,
  ]

  for (const status of ['confirmed', 'partial', 'missing'] as const) {
    const group = result.requirements.filter((requirement) => requirement.status === status)
    if (group.length === 0) continue
    out.push('', STATUS_LABEL[status])
    for (const requirement of group) {
      const importance = requirement.importance === 'mustHave' ? 'must-have' : 'nice to have'
      out.push(`- ${requirement.text} (${importance}): ${requirement.reason}`)
      for (const line of requirement.resumeLines.slice(0, MAX_LINES_QUOTED)) {
        out.push(`  Resume line ${line}: "${lines[line - 1] ?? ''}"`)
      }
      for (const fact of result.gitHub?.facts.filter((f) => requirement.gitHubFacts.includes(f.id)) ?? []) {
        const where = fact.repositories.map((r) => (r.file ? `${r.name} (${r.file})` : r.name)).join(', ')
        out.push(`  GitHub: ${fact.skill} in ${where}`)
      }
    }
  }

  const expires = new Date(analysis.expiresAt).toLocaleDateString('en', { dateStyle: 'medium' })
  out.push('', `Full report: ${url} (available until ${expires})`)
  return out.join('\n')
}

/** "March 2026": when the most recently pushed of a fact's repositories was last pushed to. */
export function lastPushed(repositories: GitHubRepository[]): string | null {
  const latest = repositories
    .map((repository) => (repository.pushedAt ? Date.parse(repository.pushedAt) : NaN))
    .filter((time) => !Number.isNaN(time))
    .sort((a, b) => b - a)[0]
  return latest === undefined
    ? null
    : new Date(latest).toLocaleDateString('en', { month: 'long', year: 'numeric', timeZone: 'UTC' })
}

export function countByStatus(requirements: RequirementMatch[]): StatusCounts {
  const counts: StatusCounts = { confirmed: 0, partial: 0, missing: 0 }
  for (const requirement of requirements) counts[requirement.status]++
  return counts
}

/**
 * "6 of 10 requirements proven", with the singular handled. `shown` replaces the count
 * while the report counts up to it.
 */
export function headline(requirements: RequirementMatch[], shown?: number): string {
  const { confirmed } = countByStatus(requirements)
  const noun = requirements.length === 1 ? 'requirement' : 'requirements'
  return `${shown ?? confirmed} of ${requirements.length} ${noun} proven`
}

/** The verdicts other than "proven", as a sentence. Empty when everything is proven. */
export function remainder(requirements: RequirementMatch[]): string {
  const { partial, missing } = countByStatus(requirements)
  const parts = [
    partial > 0 ? `${partial} partly proven` : '',
    missing > 0 ? `${missing} without evidence` : '',
  ].filter(Boolean)
  return parts.length > 0 ? `${parts.join(', ')}.` : ''
}

/**
 * A must-have counts twice as much as a nice-to-have. Mirrors Scoring.Weight on the
 * server, and is used only to size the segments of the proof bar.
 */
export function weight(requirement: RequirementMatch): number {
  return requirement.importance === 'mustHave' ? 2 : 1
}

/** The requirement to show evidence for first: the first one that has any. */
export function firstWithEvidence(requirements: RequirementMatch[]): RequirementMatch | undefined {
  return requirements.find((r) => r.resumeLines.length > 0 || r.gitHubFacts.length > 0) ?? requirements[0]
}

/** One sentence saying what produced the report and, for a model, what it cost. */
export function engineSentence(engine: string | null, usage: AnalysisResult['usage']): string {
  if (!usage) {
    return engine === 'keyword' || !engine
      ? 'Analysed by keyword matching, without a language model.'
      : `Analysed by ${engine}.`
  }

  const seconds = (usage.durationMs / 1000).toFixed(1)
  const tokens = (usage.inputTokens + usage.outputTokens).toLocaleString('en')
  const calls = usage.calls === 1 ? '1 call' : `${usage.calls} calls`
  return `Analysed by ${usage.model} in ${seconds} s, using ${calls} and ${tokens} tokens.`
}

/** The steps an analysis goes through, in order, as shown while it runs. */
export function progressSteps(usesGitHub: boolean): { stage: AnalysisStage; label: string }[] {
  return [
    { stage: 'readingVacancy' as const, label: 'Reading the vacancy' },
    ...(usesGitHub ? [{ stage: 'collectingGitHub' as const, label: 'Collecting evidence from GitHub' }] : []),
    { stage: 'matching' as const, label: 'Matching requirements to evidence' },
  ]
}

const STAGE_ORDER: AnalysisStage[] = ['queued', 'readingVacancy', 'collectingGitHub', 'matching', 'done']

/** Where a step stands relative to the stage the analysis is on. */
export function stepState(step: AnalysisStage, current: AnalysisStage): 'done' | 'active' | 'waiting' {
  const difference = STAGE_ORDER.indexOf(step) - STAGE_ORDER.indexOf(current)
  return difference < 0 ? 'done' : difference === 0 ? 'active' : 'waiting'
}

export type Span = { text: string; quoted: boolean }

/**
 * A resume line cut into the words a verdict quotes and the words around them. The server
 * stores each quote exactly as the line has it, so a quote is found by plain search; one that
 * overlaps an earlier quote is left unmarked.
 */
export function quotedSpans(line: string, quotes: string[]): Span[] {
  const ranges = quotes
    .map((quote) => ({ start: line.indexOf(quote), end: line.indexOf(quote) + quote.length }))
    .filter((range) => range.start >= 0 && range.end > range.start)
    .sort((a, b) => a.start - b.start)

  const spans: Span[] = []
  let at = 0
  for (const range of ranges) {
    if (range.start < at) continue
    if (range.start > at) spans.push({ text: line.slice(at, range.start), quoted: false })
    spans.push({ text: line.slice(range.start, range.end), quoted: true })
    at = range.end
  }
  if (at < line.length) spans.push({ text: line.slice(at), quoted: false })
  return spans
}
