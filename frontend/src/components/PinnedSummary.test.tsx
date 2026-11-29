// @vitest-environment jsdom
import { act, render, screen } from '@testing-library/react'
import { useRef } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { requirement } from '../test/dom.ts'
import { PinnedSummary } from './PinnedSummary.tsx'

type Callback = (entries: Partial<IntersectionObserverEntry>[]) => void

let report: Callback = () => {}

class FakeObserver {
  constructor(callback: Callback) {
    report = callback
  }
  observe() {}
  disconnect() {}
}

const requirements = [
  requirement({ id: 'R1', status: 'confirmed' }),
  requirement({ id: 'R2', status: 'partial' }),
  requirement({ id: 'R3', status: 'missing', importance: 'niceToHave' }),
]

function Report() {
  const heading = useRef<HTMLElement>(null)
  return (
    <>
      <PinnedSummary requirements={requirements} score={58} heading={heading} />
      <header ref={heading}>1 of 3 requirements proven</header>
    </>
  )
}

const scrolled = (top: number, isIntersecting: boolean) =>
  act(() => report([{ isIntersecting, boundingClientRect: { top } as DOMRectReadOnly }]))

describe('the pinned summary', () => {
  beforeEach(() => {
    vi.stubGlobal('IntersectionObserver', FakeObserver)
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('appears once the heading has scrolled off the top, and goes when it is back', () => {
    render(<Report />)
    expect(screen.queryByTestId('pinned-summary')).not.toBeInTheDocument()

    scrolled(-120, false)
    expect(screen.getByTestId('pinned-summary')).toHaveTextContent('1 of 3 provenScore 58')

    scrolled(40, true)
    expect(screen.queryByTestId('pinned-summary')).not.toBeInTheDocument()
  })

  it('stays away while the heading is only below the screen', () => {
    render(<Report />)

    scrolled(900, false)

    expect(screen.queryByTestId('pinned-summary')).not.toBeInTheDocument()
  })
})
