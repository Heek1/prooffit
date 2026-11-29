// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError, vacancyFromUrl } from '../api.ts'
import '../test/dom.ts'
import { VacancySheet, type VacancyDraft } from './VacancySheet.tsx'

vi.mock('../api.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api.ts')>()),
  vacancyFromUrl: vi.fn(),
}))

const fromUrl = vi.mocked(vacancyFromUrl)

const TEXT = 'Backend developer\n- ASP.NET Core\n- PostgreSQL in production'

function Sheet({ initial = { title: '', text: '' } }: { initial?: VacancyDraft }) {
  const [draft, setDraft] = useState(initial)
  return <VacancySheet draft={draft} onChange={setDraft} />
}

describe('the vacancy sheet', () => {
  beforeEach(() => {
    fromUrl.mockReset()
  })

  it('fills the title and text from a link', async () => {
    fromUrl.mockResolvedValue({ title: 'Backend developer', text: TEXT, truncated: false })
    render(<Sheet />)

    await userEvent.type(screen.getByRole('textbox', { name: /Link to the posting/ }), 'https://jobs.example/1')
    await userEvent.click(screen.getByRole('button', { name: 'Fill from link' }))

    expect(fromUrl).toHaveBeenCalledWith('https://jobs.example/1')
    expect(screen.getByRole('textbox', { name: 'Job title' })).toHaveValue('Backend developer')
    expect(screen.getByRole('textbox', { name: 'Vacancy text' })).toHaveValue(TEXT)
    expect(screen.getByRole('status')).toHaveTextContent('Check the text below')
  })

  it('reads the link on Enter without submitting the comparison form', async () => {
    fromUrl.mockResolvedValue({ title: '', text: TEXT, truncated: true })
    const compare = vi.fn((event: React.FormEvent) => event.preventDefault())
    render(
      <form onSubmit={compare}>
        <Sheet initial={{ title: 'My title', text: '' }} />
      </form>,
    )

    await userEvent.type(screen.getByRole('textbox', { name: /Link to the posting/ }), 'https://jobs.example/1{Enter}')

    expect(compare).not.toHaveBeenCalled()
    // A page without a title keeps the one already typed.
    expect(await screen.findByText(/its end was cut/)).toBeInTheDocument()
    expect(screen.getByRole('textbox', { name: 'Job title' })).toHaveValue('My title')
  })

  it("shows the server's message when the link cannot be read", async () => {
    fromUrl.mockRejectedValue(new ApiError(['The link points to a private network address, which cannot be opened.'], 400))
    render(<Sheet />)

    await userEvent.type(screen.getByRole('textbox', { name: /Link to the posting/ }), 'http://169.254.169.254/')
    await userEvent.click(screen.getByRole('button', { name: 'Fill from link' }))

    expect(await screen.findByText(/private network address/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Fill from link' })).toBeEnabled()
  })
})
