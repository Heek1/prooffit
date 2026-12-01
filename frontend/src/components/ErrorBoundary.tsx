import { Component, type ErrorInfo, type ReactNode } from 'react'
import { Link } from 'react-router'
import { useLanguage } from '../i18n/language.ts'
import { isStaleVersion } from '../staleVersion.ts'
import { PageShell } from './PageShell.tsx'

type ErrorBoundaryProps = {
  children: ReactNode
  /** The error is cleared when this changes, so moving to another page leaves it behind. */
  resetKey: string
}

type ErrorBoundaryState = { error: Error | null; resetKey: string }

/**
 * Shows a page that says what happened when rendering fails, instead of leaving the screen
 * blank. Pages are loaded on demand, so the most likely failure is a page built for a
 * version of the site that a deploy has since replaced; reloading fixes that one.
 */
export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  state: ErrorBoundaryState = { error: null, resetKey: this.props.resetKey }

  static getDerivedStateFromError(error: Error): Partial<ErrorBoundaryState> {
    return { error }
  }

  static getDerivedStateFromProps(props: ErrorBoundaryProps, state: ErrorBoundaryState): Partial<ErrorBoundaryState> | null {
    return props.resetKey === state.resetKey ? null : { error: null, resetKey: props.resetKey }
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('The page failed to render.', error, info.componentStack)
  }

  render() {
    const { error } = this.state
    if (!error) return this.props.children

    return <Failure stale={isStaleVersion(error)} />
  }
}

function Failure({ stale }: { stale: boolean }) {
  const { t } = useLanguage()
  return (
      <PageShell>
        <main className="mt-16 max-w-xl">
          <h1 className="text-3xl leading-tight font-medium tracking-tight">{t.error.title}</h1>
          <p className="mt-4 text-lg text-ink-soft">{stale ? t.error.updated : t.error.failed}</p>
          <div className="mt-6 flex flex-wrap items-center gap-x-5 gap-y-3">
            <button
              type="button"
              onClick={() => window.location.reload()}
              className="cursor-pointer rounded-sm border border-ink bg-marker px-5 py-2 font-medium hover:bg-marker-deep"
            >
              {t.error.reload}
            </button>
            <Link to="/" className="font-medium underline underline-offset-4 hover:decoration-2">
              {t.report.startNew}
            </Link>
          </div>
        </main>
      </PageShell>
  )
}
