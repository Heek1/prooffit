import { Component, type ErrorInfo, type ReactNode } from 'react'
import { Link } from 'react-router'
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

    return (
      <PageShell>
        <main className="mt-16 max-w-xl">
          <h1 className="text-3xl leading-tight font-medium tracking-tight">Something went wrong</h1>
          <p className="mt-4 text-lg text-ink-soft">
            {isStaleVersion(error)
              ? 'ProofFit was updated while this page was open. Reload to get the new version.'
              : 'This page hit an error. Reloading usually helps; your reports are kept on the server.'}
          </p>
          <div className="mt-6 flex flex-wrap items-center gap-x-5 gap-y-3">
            <button
              type="button"
              onClick={() => window.location.reload()}
              className="cursor-pointer rounded-sm border border-ink bg-marker px-5 py-2 font-medium hover:bg-marker-deep"
            >
              Reload
            </button>
            <Link to="/" className="font-medium underline underline-offset-4 hover:decoration-2">
              Start a new comparison
            </Link>
          </div>
        </main>
      </PageShell>
    )
  }
}
