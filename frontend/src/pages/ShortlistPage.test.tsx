// @vitest-environment jsdom
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError, getAnalysis } from '../api.ts'
import { analysis } from '../test/analysis.ts'
import '../test/dom.ts'
import { ShortlistPage } from './ShortlistPage.tsx'

vi.mock('../api.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api.ts')>()),
  getAnalysis: vi.fn(),
}))

const get = vi.mocked(getAnalysis)

const A = '00000000-0000-0000-0000-00000000000a'
const B = '00000000-0000-0000-0000-00000000000b'
const C = '00000000-0000-0000-0000-00000000000c'

const renderAt = (ids: string) =>
  render(
    <MemoryRouter initialEntries={[`/shortlist?ids=${ids}`]}>
      <ShortlistPage />
    </MemoryRouter>,
  )

const titles = () => screen.getAllByRole('rowheader').map((cell) => within(cell).getByRole('link').textContent)

describe('the shortlist page', () => {
  beforeEach(() => {
    get.mockReset()
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('ranks the vacancies by score and links each to its report', async () => {
    get.mockImplementation(async (id) =>
      id === A ? analysis(A, 'Backend developer', { score: 55 }) : analysis(B, 'Platform engineer', { score: 82 }),
    )
    renderAt(`${A},${B}`)

    expect(await screen.findByRole('link', { name: 'Platform engineer' })).toHaveAttribute('href', `/analyses/${B}`)
    expect(titles()).toEqual(['Platform engineer', 'Backend developer'])

    await userEvent.click(screen.getByRole('button', { name: 'Vacancy' }))
    expect(titles()).toEqual(['Backend developer', 'Platform engineer'])
    expect(screen.getByRole('columnheader', { name: 'Vacancy' })).toHaveAttribute('aria-sort', 'ascending')
  })

  it('shows a comparison still running, and fills it in when it finishes', async () => {
    let finished = false
    get.mockImplementation(async () =>
      finished ? analysis(A, 'Backend developer', { score: 61 }) : analysis(A, 'Backend developer', { status: 'running' }),
    )
    vi.useFakeTimers({ shouldAdvanceTime: true })
    renderAt(A)

    const row = (await screen.findByRole('rowheader', { name: 'Backend developer' })).closest('tr')!
    expect(within(row).getByText('Comparing…')).toBeInTheDocument()

    finished = true
    await vi.advanceTimersByTimeAsync(3000)
    expect(await within(screen.getByRole('table')).findByText('61')).toBeInTheDocument()
  })

  it('says how many comparisons are gone', async () => {
    get.mockImplementation(async (id) => {
      if (id === C) throw new ApiError(['Not found'], 404)
      return analysis(A, 'Backend developer', { score: 40 })
    })
    renderAt(`${A},${C}`)

    expect(await screen.findByText(/One comparison is no longer available/)).toBeInTheDocument()
  })
})
