// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createAnalysis, createVacancy, uploadResume, type Resume } from '../api.ts'
import { analysis } from '../test/analysis.ts'
import '../test/dom.ts'
import { SeveralPage } from './SeveralPage.tsx'

vi.mock('../api.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api.ts')>()),
  uploadResume: vi.fn(),
  createVacancy: vi.fn(),
  createAnalysis: vi.fn(),
}))

const upload = vi.mocked(uploadResume)
const saveVacancy = vi.mocked(createVacancy)
const start = vi.mocked(createAnalysis)

const TEXT = 'We need a backend developer with ASP.NET Core, PostgreSQL and Docker in production.'
const RESUME: Resume = { id: 'r1', fileName: 'cv.pdf', pageCount: 1, text: 'Backend developer', uploadedAt: '', ignoredCharacters: 0 }

function Where() {
  const location = useLocation()
  return <p data-testid="where">{location.pathname + location.search}</p>
}

function renderPage() {
  const view = render(
    <MemoryRouter initialEntries={['/several']}>
      <Routes>
        <Route path="/several" element={<SeveralPage />} />
        <Route path="/shortlist" element={<Where />} />
      </Routes>
    </MemoryRouter>,
  )
  return view
}

async function uploadTheResume(container: HTMLElement) {
  upload.mockResolvedValue(RESUME)
  await userEvent.upload(container.querySelector<HTMLInputElement>('input[type="file"]')!, new File(['%PDF'], 'cv.pdf', { type: 'application/pdf' }))
  await screen.findByText('cv.pdf, 1 page')
}

async function fill(index: number, title: string, text = TEXT) {
  await userEvent.type(screen.getAllByRole('textbox', { name: 'Job title' })[index], title)
  await userEvent.click(screen.getAllByRole('textbox', { name: 'Vacancy text' })[index])
  await userEvent.paste(text)
}

describe('comparing one resume with several vacancies', () => {
  beforeEach(() => {
    upload.mockReset()
    saveVacancy.mockReset()
    start.mockReset()
  })

  it('starts a comparison for each vacancy filled in and opens the shortlist', async () => {
    saveVacancy.mockImplementation(async (draft) => ({ id: `v-${draft.title}`, title: draft.title, text: draft.text, createdAt: '' }))
    start.mockImplementation(async ({ vacancyId }) => analysis(vacancyId === 'v-Backend' ? 'a1' : 'a2', 'x', { status: 'queued' }))
    const { container } = renderPage()

    await uploadTheResume(container)
    await fill(0, 'Backend')
    await fill(1, 'Platform')
    // A third sheet added and left empty is not used.
    await userEvent.click(screen.getByRole('button', { name: 'Add another vacancy' }))
    await userEvent.click(screen.getByRole('button', { name: 'Compare with all' }))

    expect(await screen.findByTestId('where')).toHaveTextContent('/shortlist?ids=a1,a2')
    expect(saveVacancy).toHaveBeenCalledTimes(2)
    expect(start).toHaveBeenCalledWith({ resumeId: 'r1', vacancyId: 'v-Backend', gitHubLogin: null })
  })

  it('says what is missing before starting anything', async () => {
    renderPage()

    await fill(0, 'Backend', 'Too short')
    await userEvent.click(screen.getByRole('button', { name: 'Compare with all' }))

    expect(screen.getByText('Upload a resume.')).toBeInTheDocument()
    expect(screen.getByText('Add at least two vacancies to compare.')).toBeInTheDocument()
    expect(screen.getByText(/Paste the full text of vacancy 1/)).toBeInTheDocument()
    expect(saveVacancy).not.toHaveBeenCalled()
  })

  it('stops at five vacancies, and lets an extra one be removed', async () => {
    renderPage()

    for (let i = 0; i < 3; i++) await userEvent.click(screen.getByRole('button', { name: 'Add another vacancy' }))

    expect(screen.getAllByRole('textbox', { name: 'Job title' })).toHaveLength(5)
    expect(screen.queryByRole('button', { name: 'Add another vacancy' })).not.toBeInTheDocument()

    await userEvent.click(screen.getAllByRole('button', { name: 'Remove' })[4])
    expect(screen.getAllByRole('textbox', { name: 'Job title' })).toHaveLength(4)
  })
})
