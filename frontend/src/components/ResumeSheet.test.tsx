// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError, pasteResume, uploadResume, type Resume } from '../api.ts'
import '../test/dom.ts'
import { ResumeSheet } from './ResumeSheet.tsx'

vi.mock('../api.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api.ts')>()),
  pasteResume: vi.fn(),
  uploadResume: vi.fn(),
}))

const paste = vi.mocked(pasteResume)
const upload = vi.mocked(uploadResume)

const RESUME_TEXT = 'Backend developer\nFive years with ASP.NET Core and PostgreSQL'

// Pasted rather than typed: a resume arrives by paste, and typing it key by key is slow enough
// to run out of time when the whole suite runs at once.
async function pasteText(text: string) {
  await userEvent.click(screen.getByRole('textbox', { name: 'Resume text' }))
  await userEvent.paste(text)
}

function resume(overrides: Partial<Resume> = {}): Resume {
  return { id: 'r1', fileName: 'cv.pdf', pageCount: 2, text: RESUME_TEXT, uploadedAt: '', ignoredCharacters: 0, ...overrides }
}

describe('the resume sheet', () => {
  beforeEach(() => {
    paste.mockReset()
    upload.mockReset()
  })

  it('takes a pasted resume and hands back what the server stored', async () => {
    const stored = resume({ fileName: 'Pasted text', pageCount: 0 })
    paste.mockResolvedValue(stored)
    const onChange = vi.fn()
    render(<ResumeSheet resume={null} onChange={onChange} />)

    await userEvent.click(screen.getByRole('button', { name: 'Paste the text instead' }))
    await pasteText(RESUME_TEXT)
    await userEvent.click(screen.getByRole('button', { name: 'Use this text' }))

    expect(paste).toHaveBeenCalledWith(RESUME_TEXT)
    expect(onChange).toHaveBeenCalledWith(stored)
  })

  it('saves the text without submitting the comparison form it sits in', async () => {
    paste.mockResolvedValue(resume({ fileName: 'Pasted text', pageCount: 0 }))
    const compare = vi.fn((event: SubmitEvent | React.FormEvent) => event.preventDefault())
    render(
      <form onSubmit={compare}>
        <ResumeSheet resume={null} onChange={() => {}} />
      </form>,
    )

    await userEvent.click(screen.getByRole('button', { name: 'Paste the text instead' }))
    await pasteText(RESUME_TEXT)
    await userEvent.click(screen.getByRole('button', { name: 'Use this text' }))

    expect(paste).toHaveBeenCalled()
    expect(compare).not.toHaveBeenCalled()
  })

  it('asks for more than a few words before sending', async () => {
    render(<ResumeSheet resume={null} onChange={() => {}} />)

    await userEvent.click(screen.getByRole('button', { name: 'Paste the text instead' }))
    await userEvent.type(screen.getByRole('textbox', { name: 'Resume text' }), 'Developer')
    await userEvent.click(screen.getByRole('button', { name: 'Use this text' }))

    expect(screen.getByText('Paste at least 50 characters of the resume.')).toBeInTheDocument()
    expect(paste).not.toHaveBeenCalled()
  })

  it("shows the server's message when it refuses the text", async () => {
    paste.mockRejectedValue(new ApiError(['Too many requests. Wait a few minutes and try again.'], 429))
    render(<ResumeSheet resume={null} onChange={() => {}} />)

    await userEvent.click(screen.getByRole('button', { name: 'Paste the text instead' }))
    await pasteText(RESUME_TEXT)
    await userEvent.click(screen.getByRole('button', { name: 'Use this text' }))

    expect(await screen.findByText('Too many requests. Wait a few minutes and try again.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Use this text' })).toBeEnabled()
  })

  it('goes back to the upload and accepts PDF and Word files', async () => {
    const { container } = render(<ResumeSheet resume={null} onChange={() => {}} />)

    await userEvent.click(screen.getByRole('button', { name: 'Paste the text instead' }))
    await userEvent.click(screen.getByRole('button', { name: 'Upload a file instead' }))

    expect(screen.getByText('Choose a resume: PDF or Word')).toBeInTheDocument()
    const input = container.querySelector('input[type="file"]')!
    expect(input.getAttribute('accept')).toContain('.docx')
    expect(input.getAttribute('accept')).toContain('.pdf')
  })

  it('uploads a chosen Word document', async () => {
    const stored = resume({ fileName: 'cv.docx', pageCount: 0 })
    upload.mockResolvedValue(stored)
    const onChange = vi.fn()
    const { container } = render(<ResumeSheet resume={null} onChange={onChange} />)
    const file = new File(['PK'], 'cv.docx', { type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' })

    await userEvent.upload(container.querySelector<HTMLInputElement>('input[type="file"]')!, file)

    expect(upload).toHaveBeenCalledWith(file)
    expect(onChange).toHaveBeenCalledWith(stored)
  })

  it('names the pages of a PDF, and only the name of a file without pages', () => {
    const { rerender } = render(<ResumeSheet resume={resume()} onChange={() => {}} />)
    expect(screen.getByText('cv.pdf, 2 pages')).toBeInTheDocument()

    rerender(<ResumeSheet resume={resume({ fileName: 'Pasted text', pageCount: 0 })} onChange={() => {}} />)
    expect(screen.getByText('Pasted text')).toBeInTheDocument()
  })
})
