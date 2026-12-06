// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError, suggestLine } from '../api.ts'
import '../test/dom.ts'
import { SuggestLine } from './SuggestLine.tsx'

vi.mock('../api.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api.ts')>()),
  suggestLine: vi.fn(),
}))

const suggest = vi.mocked(suggestLine)

describe('a suggested resume line', () => {
  beforeEach(() => {
    suggest.mockReset()
  })

  it('shows the line as it is and as it could read, with a warning to use it only if true', async () => {
    suggest.mockResolvedValue({ line: 2, before: 'Built services in C#', after: 'Built C# services in containers', note: 'Says where they ran.' })
    render(<SuggestLine analysisId="a1" requirementId="R3" />)

    await userEvent.click(screen.getByRole('button', { name: 'Suggest a resume line' }))

    expect(suggest).toHaveBeenCalledWith('a1', 'R3')
    expect(screen.getByText('Built services in C#')).toBeInTheDocument()
    expect(screen.getByText('Built C# services in containers')).toBeInTheDocument()
    expect(screen.getByText(/Use it only if it is true/)).toBeInTheDocument()
  })

  it('shows only the note when the resume has nothing to build on', async () => {
    suggest.mockResolvedValue({ line: null, before: null, after: null, note: 'Nothing in the resume shows this requirement.' })
    render(<SuggestLine analysisId="a1" requirementId="R3" />)

    await userEvent.click(screen.getByRole('button', { name: 'Suggest a resume line' }))

    expect(screen.getByText('Nothing in the resume shows this requirement.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Copy the line' })).not.toBeInTheDocument()
  })

  it("shows the server's reason when it cannot suggest", async () => {
    suggest.mockRejectedValue(new ApiError(['Suggestions need a language model, and this server has none configured.'], 400))
    render(<SuggestLine analysisId="a1" requirementId="R3" />)

    await userEvent.click(screen.getByRole('button', { name: 'Suggest a resume line' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('need a language model')
  })
})
