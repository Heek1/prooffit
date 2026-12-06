import { useState } from 'react'
import { ApiError, suggestLine, type LineSuggestion } from '../api.ts'
import { useLanguage } from '../i18n/language.ts'

const link = 'cursor-pointer text-sm font-medium underline underline-offset-4 hover:decoration-2 disabled:cursor-default disabled:opacity-60'

/**
 * Asks, on request, how one resume line could show a requirement plainly. The suggestion uses
 * only what the resume already says (the server refuses one that adds a technology), and the
 * candidate is told to use it only if it is true.
 */
export function SuggestLine({ analysisId, requirementId }: { analysisId: string; requirementId: string }) {
  const { t } = useLanguage()
  const [state, setState] = useState<
    { phase: 'idle' } | { phase: 'asking' } | { phase: 'done'; suggestion: LineSuggestion } | { phase: 'failed'; message: string }
  >({ phase: 'idle' })
  const [copied, setCopied] = useState(false)

  async function ask() {
    setState({ phase: 'asking' })
    try {
      setState({ phase: 'done', suggestion: await suggestLine(analysisId, requirementId) })
    } catch (error) {
      setState({ phase: 'failed', message: error instanceof ApiError ? error.messages.join(' ') : t.list.suggestFailed })
    }
  }

  if (state.phase === 'idle' || state.phase === 'asking') {
    return (
      <button type="button" onClick={() => void ask()} disabled={state.phase === 'asking'} className={`mt-2 print:hidden ${link}`}>
        {state.phase === 'asking' ? t.list.suggesting : t.list.suggest}
      </button>
    )
  }

  if (state.phase === 'failed') {
    return (
      <p role="alert" className="mt-2 text-sm text-fail print:hidden">
        {state.message}
      </p>
    )
  }

  const { suggestion } = state
  return (
    <div className="mt-3 rounded-sm border border-rule bg-sheet px-3 py-2 text-sm print:hidden" role="status">
      {suggestion.after && suggestion.before ? (
        <dl className="space-y-1.5">
          <div>
            <dt className="text-ink-soft">{t.list.before}</dt>
            <dd className="font-serif text-ink-soft line-through">{suggestion.before}</dd>
          </div>
          <div>
            <dt className="text-ink-soft">{t.list.after}</dt>
            <dd className="font-serif">
              <mark className="quoted">{suggestion.after}</mark>
            </dd>
          </div>
        </dl>
      ) : null}
      <p className="mt-2 text-ink-soft">{suggestion.note}</p>
      {suggestion.after && (
        <div className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-1">
          <button
            type="button"
            className={link}
            onClick={() => {
              void navigator.clipboard?.writeText(suggestion.after ?? '').then(() => setCopied(true))
            }}
          >
            {copied ? t.list.copied : t.list.copy}
          </button>
          <span className="text-ink-soft">{t.list.onlyIfTrue}</span>
        </div>
      )}
    </div>
  )
}
