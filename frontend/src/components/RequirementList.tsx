import type { GitHubFact, Importance, RequirementMatch } from '../api.ts'
import { useLanguage } from '../i18n/language.ts'
import { lastPushed, quotedSpans } from '../report.ts'
import { SuggestLine } from './SuggestLine.tsx'

type RequirementListProps = {
  requirements: RequirementMatch[]
  resumeLines: string[]
  facts: GitHubFact[]
  selectedId: string | null
  onSelect: (id: string) => void
  /** When given, a requirement not yet proven offers a suggested resume line. */
  analysisId?: string
}

const SECTIONS: Importance[] = ['mustHave', 'niceToHave']

/** Every requirement with its verdict, the reason, and the evidence quoted in place. */
export function RequirementList({ requirements, resumeLines, facts, selectedId, onSelect, analysisId }: RequirementListProps) {
  const { t } = useLanguage()
  return (
    <div className="space-y-8">
      {SECTIONS.map((importance) => {
        const title = t.importance[importance]
        const group = requirements.filter((requirement) => requirement.importance === importance)
        if (group.length === 0) return null

        return (
          <section key={importance}>
            <h2 className="font-semibold">{title}</h2>
            <ul className="mt-2 divide-y divide-rule border-y border-rule">
              {group.map((requirement) => (
                <RequirementRow
                  key={requirement.id}
                  requirement={requirement}
                  resumeLines={resumeLines}
                  facts={facts}
                  selected={requirement.id === selectedId}
                  onSelect={() => onSelect(requirement.id)}
                  analysisId={analysisId}
                />
              ))}
            </ul>
          </section>
        )
      })}
    </div>
  )
}

type RequirementRowProps = {
  requirement: RequirementMatch
  resumeLines: string[]
  facts: GitHubFact[]
  selected: boolean
  onSelect: () => void
  analysisId?: string
}

function RequirementRow({ requirement, resumeLines, facts, selected, onSelect, analysisId }: RequirementRowProps) {
  const { t } = useLanguage()
  const cited = facts.filter((fact) => requirement.gitHubFacts.includes(fact.id))
  const hasEvidence = requirement.resumeLines.length > 0 || cited.length > 0

  return (
    <li
      data-requirement={requirement.id}
      className={`border-l-2 py-4 pr-2 pl-3 ${selected ? 'border-l-ink bg-sheet/70' : 'border-l-transparent'}`}
    >
      {/* Choosing a requirement marks its evidence in the resume and GitHub panels. */}
      <button
        type="button"
        onClick={onSelect}
        aria-pressed={selected}
        className="flex w-full cursor-pointer items-baseline gap-3 text-left"
      >
        <span className={`mark mark-${requirement.status} translate-y-0.5`} aria-hidden="true" />
        <span className="flex-1 font-medium">{requirement.text}</span>
        <span className="shrink-0 text-sm text-ink-soft">{t.status[requirement.status]}</span>
      </button>

      <div className="mt-1 pl-[1.625rem]">
        <p className="text-ink-soft">{requirement.reason}</p>
        {analysisId && requirement.status !== 'confirmed' && (
          <SuggestLine analysisId={analysisId} requirementId={requirement.id} />
        )}

        {hasEvidence && (
          <ul className="mt-3 space-y-1.5 border-l-2 border-marker-deep pl-3">
            {requirement.resumeLines.map((line) => (
              <li key={line} className="grid grid-cols-[1.75rem_minmax(0,1fr)] items-baseline gap-2">
                <span className="text-right text-xs text-ink-soft tabular-nums">
                  <span className="sr-only">{t.list.resumeLine}</span>
                  {line}
                </span>
                <span className="font-serif text-[0.95rem] leading-relaxed">
                  <QuotedLine
                    text={resumeLines[line - 1] ?? ''}
                    quotes={(requirement.quotes ?? []).filter((quote) => quote.line === line).map((quote) => quote.text)}
                  />
                </span>
              </li>
            ))}
            {cited.map((fact) => (
              <li key={fact.id} className="text-sm">
                <FactSentence fact={fact} />
              </li>
            ))}
          </ul>
        )}
      </div>
    </li>
  )
}

/** A resume line with the words the verdict rests on marked. */
function QuotedLine({ text, quotes }: { text: string; quotes: string[] }) {
  return quotedSpans(text, quotes).map((span, index) =>
    span.quoted ? (
      <mark key={index} className="quoted">
        {span.text}
      </mark>
    ) : (
      span.text
    ),
  )
}

const MAX_REPOSITORIES_SHOWN = 3

/** "On GitHub: Docker in shop-api, infra and 2 more", with each repository linked. */
export function FactSentence({ fact }: { fact: GitHubFact }) {
  const shown = fact.repositories.slice(0, MAX_REPOSITORIES_SHOWN)
  const hidden = fact.repositories.length - shown.length
  const { t } = useLanguage()
  const pushed = lastPushed(fact.repositories, t.locale)

  return (
    <>
      {t.list.onGitHub}
      {fact.skill}
      {t.list.in}
      {shown.map((repository, index) => (
        <span key={repository.url}>
          {index > 0 && ', '}
          <a href={repository.url} target="_blank" rel="noreferrer" className="underline underline-offset-2 hover:decoration-2">
            {repository.name}
          </a>
          {/* The file the rule matched, so the fact can be checked in one click. */}
          {repository.file && repository.fileUrl && (
            <>
              {' ('}
              <a
                href={repository.fileUrl}
                target="_blank"
                rel="noreferrer"
                className="font-mono text-[0.8rem] underline underline-offset-2 hover:decoration-2"
              >
                {repository.file}
              </a>
              {')'}
            </>
          )}
        </span>
      ))}
      {hidden > 0 && t.list.more(hidden)}
      {pushed && <span className="text-ink-soft">{t.list.lastPushed(pushed)}</span>}
    </>
  )
}
