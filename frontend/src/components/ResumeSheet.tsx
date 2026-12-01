import { useState, type DragEvent } from 'react'
import { ApiError, pasteResume, uploadResume, type Resume } from '../api.ts'
import { RESUME_FILE_BYTES, RESUME_PAGES, RESUME_TEXT_MAX_LENGTH, RESUME_TEXT_MIN_LENGTH } from '../limits.ts'
import { useLanguage } from '../i18n/language.ts'
import { DocumentText } from './DocumentText.tsx'
import { ErrorList, Sheet, TextButton } from './Sheet.tsx'

type ResumeSheetProps = {
  resume: Resume | null
  onChange: (resume: Resume | null) => void
}

// The server decides the format from the file's content; this only filters the picker.
const ACCEPTED = '.pdf,.docx,application/pdf,application/vnd.openxmlformats-officedocument.wordprocessingml.document'

const field = 'block w-full rounded-sm border border-field bg-input px-3 py-2 text-base font-normal hover:border-ink'

export function ResumeSheet({ resume, onChange }: ResumeSheetProps) {
  const [pasting, setPasting] = useState(false)
  const { t } = useLanguage()

  if (resume) {
    return (
      <Sheet
        title={t.resume.title}
        detail={describe(resume, t.resume.pages)}
        action={<TextButton onClick={() => onChange(null)}>{t.resume.replace}</TextButton>}
      >
        {resume.ignoredCharacters > 0 && (
          <p role="status" className="mb-3 border-l-4 border-marker-deep bg-desk/50 px-3 py-2 text-sm">
            {t.resume.hidden(resume.ignoredCharacters.toLocaleString(t.locale))}
          </p>
        )}
        <DocumentText text={resume.text} label={t.resume.textLabel} />
      </Sheet>
    )
  }

  return pasting ? (
    <PasteForm onSaved={onChange} onCancel={() => setPasting(false)} />
  ) : (
    <UploadForm onSaved={onChange} onPaste={() => setPasting(true)} />
  )
}

/** "cv.pdf, 2 pages", or just the name for a Word document or pasted text, which have no pages. */
function describe(resume: Resume, pages: (count: number) => string): string {
  if (resume.pageCount === 0) return resume.fileName
  return `${resume.fileName}, ${pages(resume.pageCount)}`
}

function UploadForm({ onSaved, onPaste }: { onSaved: (resume: Resume) => void; onPaste: () => void }) {
  const { t } = useLanguage()
  const [uploading, setUploading] = useState(false)
  const [dragging, setDragging] = useState(false)
  const [errors, setErrors] = useState<string[]>([])

  async function upload(file: File | undefined) {
    if (!file || uploading) return
    if (file.size > RESUME_FILE_BYTES) {
      setErrors([t.resume.tooLarge(RESUME_FILE_BYTES / (1024 * 1024))])
      return
    }

    setUploading(true)
    setErrors([])
    try {
      onSaved(await uploadResume(file))
    } catch (error) {
      setErrors(error instanceof ApiError ? error.messages : [t.resume.uploadFailed])
    } finally {
      setUploading(false)
    }
  }

  function drop(event: DragEvent) {
    event.preventDefault()
    setDragging(false)
    void upload(event.dataTransfer.files[0])
  }

  return (
    <Sheet title={t.resume.title} action={<TextButton onClick={onPaste}>{t.resume.pasteInstead}</TextButton>}>
      <label
        onDragOver={(event) => {
          event.preventDefault()
          setDragging(true)
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={drop}
        className={`dropzone flex min-h-72 cursor-pointer flex-col items-center justify-center gap-2 rounded-sm border-2 border-dashed px-6 py-10 text-center ${
          dragging ? 'border-ink bg-marker/40' : 'border-field hover:border-ink'
        }`}
      >
        <input
          type="file"
          accept={ACCEPTED}
          className="sr-only"
          disabled={uploading}
          onChange={(event) => {
            void upload(event.target.files?.[0])
            // Clearing the value lets the same file be picked again after an error.
            event.target.value = ''
          }}
        />
        <span className="text-lg font-medium">
          {uploading ? t.resume.reading : t.resume.choose}
        </span>
        <span className="text-sm text-ink-soft">
          {t.resume.dropHint(RESUME_FILE_BYTES / (1024 * 1024), RESUME_PAGES)}
        </span>
      </label>
      <ErrorList messages={errors} />
    </Sheet>
  )
}

function PasteForm({ onSaved, onCancel }: { onSaved: (resume: Resume) => void; onCancel: () => void }) {
  const { t } = useLanguage()
  const [text, setText] = useState('')
  const [saving, setSaving] = useState(false)
  const [errors, setErrors] = useState<string[]>([])

  async function save() {
    if (saving) return
    if (text.trim().length < RESUME_TEXT_MIN_LENGTH) {
      setErrors([t.resume.tooShort(RESUME_TEXT_MIN_LENGTH)])
      return
    }

    setSaving(true)
    setErrors([])
    try {
      onSaved(await pasteResume(text))
    } catch (error) {
      setErrors(error instanceof ApiError ? error.messages : [t.resume.saveFailed])
      setSaving(false)
    }
  }

  return (
    <Sheet title={t.resume.title} action={<TextButton onClick={onCancel}>{t.resume.uploadInstead}</TextButton>}>
      {/* Not a form of its own: the sheet sits inside the page's comparison form, and a
          form inside a form would submit that one instead. */}
      <div>
        <label htmlFor="resume-text" className="block text-sm font-medium">
          {t.resume.textLabel}
        </label>
        <p id="resume-hint" className="mt-1 text-sm text-ink-soft">
          {t.resume.textHint}
        </p>
        <textarea
          id="resume-text"
          value={text}
          onChange={(event) => setText(event.target.value)}
          maxLength={RESUME_TEXT_MAX_LENGTH}
          rows={11}
          aria-describedby="resume-hint resume-length"
          className={`${field} mt-2 resize-y font-serif leading-relaxed`}
        />
        <div className="mt-2 flex flex-wrap items-center justify-between gap-3">
          <p id="resume-length" className="text-sm text-ink-soft tabular-nums">
            {t.resume.characters(text.length.toLocaleString(t.locale), RESUME_TEXT_MAX_LENGTH.toLocaleString(t.locale))}
          </p>
          <button
            type="button"
            onClick={() => void save()}
            disabled={saving}
            className="cursor-pointer rounded-sm border border-ink bg-marker px-5 py-2 font-medium hover:bg-marker-deep disabled:cursor-default disabled:opacity-60"
          >
            {saving ? t.resume.saving : t.resume.useText}
          </button>
        </div>
        <ErrorList messages={errors} />
      </div>
    </Sheet>
  )
}
