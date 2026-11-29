// @vitest-environment jsdom
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { getUsage, type Usage, type UsageFigures } from '../api.ts'
import '../test/dom.ts'
import { UsagePage } from './UsagePage.tsx'

vi.mock('../api.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api.ts')>()),
  getUsage: vi.fn(),
}))

const usage = vi.mocked(getUsage)

function figures(overrides: Partial<UsageFigures> = {}): UsageFigures {
  return { calls: 0, failed: 0, fellBack: 0, inputTokens: 0, outputTokens: 0, medianMs: 0, p95Ms: 0, estimatedCost: 0, ...overrides }
}

const WEEK: Usage = {
  days: 7,
  total: figures({ calls: 4, failed: 1, fellBack: 1, inputTokens: 3000, outputTokens: 300, medianMs: 900, p95Ms: 2400, estimatedCost: null }),
  models: [
    { model: 'gemini-3.5-flash', figures: figures({ calls: 3, failed: 1, inputTokens: 2000, outputTokens: 200, medianMs: 800, p95Ms: 1200 }) },
    { model: 'gpt-4.1-mini', figures: figures({ calls: 1, fellBack: 1, inputTokens: 1000, outputTokens: 100, medianMs: 2400, p95Ms: 2400, estimatedCost: 0.0012 }) },
  ],
  purposes: [{ purpose: 'match', figures: figures({ calls: 4 }) }],
  byDay: [
    { date: '2026-11-28', calls: 1, failed: 0 },
    { date: '2026-11-29', calls: 3, failed: 1 },
  ],
}

const renderPage = () =>
  render(
    <MemoryRouter>
      <UsagePage />
    </MemoryRouter>,
  )

describe('the usage page', () => {
  beforeEach(() => {
    usage.mockReset()
  })

  it('shows the totals, a row per model and a line per day', async () => {
    usage.mockResolvedValue(WEEK)
    renderPage()

    expect(await screen.findByText('25% of calls')).toBeInTheDocument()
    expect(screen.getByText('a model has no price set')).toBeInTheDocument()

    const gemini = screen.getByRole('rowheader', { name: 'gemini-3.5-flash' }).closest('tr')!
    expect(within(gemini).getByText('2,000 / 200')).toBeInTheDocument()
    expect(within(gemini).getByText('800 ms / 1.2 s')).toBeInTheDocument()
    const gpt = screen.getByRole('rowheader', { name: 'gpt-4.1-mini' }).closest('tr')!
    expect(within(gpt).getByText('< $0.01')).toBeInTheDocument()

    expect(screen.getByRole('rowheader', { name: 'Matching evidence' })).toBeInTheDocument()
    expect(screen.getByText('2026-11-29').parentElement).toHaveTextContent('3 calls, 1 failed')
  })

  it('asks for another period when a button is pressed', async () => {
    usage.mockResolvedValue(WEEK)
    renderPage()
    await screen.findByText('25% of calls')

    await userEvent.click(screen.getByRole('button', { name: 'Last 30 days' }))

    expect(usage).toHaveBeenLastCalledWith(30)
    expect(screen.getByRole('button', { name: 'Last 30 days' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('says so when the model was not called', async () => {
    usage.mockResolvedValue({ ...WEEK, total: figures(), models: [], purposes: [], byDay: [] })
    renderPage()

    expect(await screen.findByText(/No model calls in this period/)).toBeInTheDocument()
  })
})
