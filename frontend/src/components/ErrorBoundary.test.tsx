// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Link, MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '../test/dom.ts'
import { isStaleVersion } from '../staleVersion.ts'
import { ErrorBoundary } from './ErrorBoundary.tsx'

function Broken({ message }: { message: string }): never {
  throw new Error(message)
}

function Pages({ message }: { message: string }) {
  const { pathname } = useLocation()
  return (
    <ErrorBoundary resetKey={pathname}>
      <Routes>
        <Route path="/broken" element={<Broken message={message} />} />
        <Route path="/" element={<p>Start page</p>} />
      </Routes>
    </ErrorBoundary>
  )
}

function renderAt(path: string, message = 'Cannot read properties of undefined') {
  render(
    <MemoryRouter initialEntries={[path]}>
      <Pages message={message} />
    </MemoryRouter>,
  )
}

describe('when a page fails to render', () => {
  // React reports the caught error to the console; the boundary logs it too.
  beforeEach(() => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
  })
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('shows what happened instead of a blank page', () => {
    renderAt('/broken')

    expect(screen.getByRole('heading', { name: 'Something went wrong' })).toBeInTheDocument()
    expect(screen.getByText(/Reloading usually helps/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reload' })).toBeInTheDocument()
  })

  it('asks for a reload when a newer deploy replaced the page', () => {
    renderAt('/broken', 'Failed to fetch dynamically imported module: https://prooffit.onrender.com/assets/ReportPage-abc.js')

    expect(screen.getByText(/updated while this page was open/)).toBeInTheDocument()
  })

  it('clears the error when the user moves to another page', async () => {
    renderAt('/broken')

    await userEvent.click(screen.getByRole('link', { name: 'Start a new comparison' }))

    expect(screen.getByText('Start page')).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Something went wrong' })).not.toBeInTheDocument()
  })

  it('passes a healthy page through untouched', () => {
    render(
      <MemoryRouter>
        <ErrorBoundary resetKey="/">
          <Link to="/">Fine</Link>
        </ErrorBoundary>
      </MemoryRouter>,
    )

    expect(screen.getByRole('link', { name: 'Fine' })).toBeInTheDocument()
  })
})

describe('recognising a stale page', () => {
  it('knows the messages browsers give for a missing page file', () => {
    expect(isStaleVersion(new Error('Failed to fetch dynamically imported module: /assets/a.js'))).toBe(true)
    expect(isStaleVersion(new Error('Importing a module script failed.'))).toBe(true)
    expect(isStaleVersion(new Error('error loading dynamically imported module: /assets/a.js'))).toBe(true)
    expect(isStaleVersion(new Error('x is undefined'))).toBe(false)
  })
})
