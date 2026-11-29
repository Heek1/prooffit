import { useState } from 'react'
import { ApiError, vacancyFromUrl } from '../api.ts'
import { VACANCY_TEXT_MAX_LENGTH, VACANCY_TITLE_LENGTH } from '../limits.ts'
import { ErrorList, Sheet } from './Sheet.tsx'

export type VacancyDraft = { title: string; text: string }

type VacancySheetProps = {
  draft: VacancyDraft
  onChange: (draft: VacancyDraft) => void
}

const field =
  'mt-1 block w-full rounded-sm border border-field bg-input px-3 py-2 text-base font-normal hover:border-ink'

/** The vacancy being written. It is saved when the comparison starts, not before. */
export function VacancySheet({ draft, onChange }: VacancySheetProps) {
  return (
    <Sheet title="Vacancy">
      <LinkReader onRead={onChange} current={draft} />

      <label className="mt-4 block text-sm font-medium">
        Job title
        <input
          value={draft.title}
          onChange={(event) => onChange({ ...draft, title: event.target.value })}
          maxLength={VACANCY_TITLE_LENGTH}
          className={field}
        />
      </label>

      {/* The hint sits outside the label so it is read as a description, not as the name. */}
      <label htmlFor="vacancy-text" className="mt-4 block text-sm font-medium">
        Vacancy text
      </label>
      <p id="vacancy-hint" className="text-sm text-ink-soft">
        Paste the whole posting: responsibilities, requirements, nice-to-haves.
      </p>
      <textarea
        id="vacancy-text"
        value={draft.text}
        onChange={(event) => onChange({ ...draft, text: event.target.value })}
        maxLength={VACANCY_TEXT_MAX_LENGTH}
        rows={11}
        aria-describedby="vacancy-hint vacancy-length"
        className={`${field} resize-y font-serif leading-relaxed`}
      />
      <p id="vacancy-length" className="mt-2 text-sm text-ink-soft tabular-nums">
        {draft.text.length.toLocaleString('en')} of {VACANCY_TEXT_MAX_LENGTH.toLocaleString('en')} characters
      </p>
    </Sheet>
  )
}

/**
 * Fills the title and text from a posting's link. Not a form of its own: the sheet sits inside
 * the page's comparison form, and a form inside a form would submit that one instead.
 */
function LinkReader({ current, onRead }: { current: VacancyDraft; onRead: (draft: VacancyDraft) => void }) {
  const [url, setUrl] = useState('')
  const [reading, setReading] = useState(false)
  const [errors, setErrors] = useState<string[]>([])
  const [note, setNote] = useState<string | null>(null)

  async function read() {
    if (reading || url.trim().length === 0) return
    setReading(true)
    setErrors([])
    setNote(null)
    try {
      const found = await vacancyFromUrl(url.trim())
      // A page without a usable title keeps whatever the visitor already typed.
      onRead({ title: found.title || current.title, text: found.text })
      setNote(
        found.truncated
          ? 'The page was longer than a vacancy may be, so its end was cut. Check the text below.'
          : 'Read from the page. Check the text below before comparing.',
      )
    } catch (error) {
      setErrors(error instanceof ApiError ? error.messages : ['The page could not be read. Paste the text instead.'])
    } finally {
      setReading(false)
    }
  }

  return (
    <div>
      <label htmlFor="vacancy-url" className="block text-sm font-medium">
        Link to the posting <span className="font-normal text-ink-soft">(optional)</span>
      </label>
      <div className="mt-1 flex gap-2">
        <input
          id="vacancy-url"
          type="url"
          inputMode="url"
          placeholder="https://"
          value={url}
          onChange={(event) => setUrl(event.target.value)}
          onKeyDown={(event) => {
            // Enter would submit the comparison form; here it reads the link.
            if (event.key === 'Enter') {
              event.preventDefault()
              void read()
            }
          }}
          className={`${field} mt-0 min-w-0 flex-1`}
        />
        <button
          type="button"
          onClick={() => void read()}
          disabled={reading || url.trim().length === 0}
          className="shrink-0 cursor-pointer rounded-sm border border-ink px-4 py-2 font-medium hover:bg-marker disabled:cursor-default disabled:opacity-60"
        >
          {reading ? 'Reading…' : 'Fill from link'}
        </button>
      </div>
      {note && (
        <p role="status" className="mt-2 text-sm text-ink-soft">
          {note}
        </p>
      )}
      <ErrorList messages={errors} />
    </div>
  )
}
