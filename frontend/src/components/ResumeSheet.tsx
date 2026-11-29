import { useState, type DragEvent } from 'react'
import { ApiError, pasteResume, uploadResume, type Resume } from '../api.ts'
import { RESUME_FILE_BYTES, RESUME_PAGES, RESUME_TEXT_MAX_LENGTH, RESUME_TEXT_MIN_LENGTH } from '../limits.ts'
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

  if (resume) {
    return (
      <Sheet
        title="Resume"
        detail={describe(resume)}
        action={<TextButton onClick={() => onChange(null)}>Replace</TextButton>}
      >
        {resume.ignoredCharacters > 0 && (
          <p role="status" className="mb-3 border-l-4 border-marker-deep bg-desk/50 px-3 py-2 text-sm">
            This file holds {resume.ignoredCharacters.toLocaleString('en')} characters of text a reader cannot see,
            such as white or tiny text. They were left out and count as no evidence.
          </p>
        )}
        <DocumentText text={resume.text} label="Resume text" />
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
function describe(resume: Resume): string {
  if (resume.pageCount === 0) return resume.fileName
  return `${resume.fileName}, ${resume.pageCount === 1 ? '1 page' : `${resume.pageCount} pages`}`
}

function UploadForm({ onSaved, onPaste }: { onSaved: (resume: Resume) => void; onPaste: () => void }) {
  const [uploading, setUploading] = useState(false)
  const [dragging, setDragging] = useState(false)
  const [errors, setErrors] = useState<string[]>([])

  async function upload(file: File | undefined) {
    if (!file || uploading) return
    if (file.size > RESUME_FILE_BYTES) {
      setErrors([`The file is larger than ${RESUME_FILE_BYTES / (1024 * 1024)} MB.`])
      return
    }

    setUploading(true)
    setErrors([])
    try {
      onSaved(await uploadResume(file))
    } catch (error) {
      setErrors(error instanceof ApiError ? error.messages : ['The upload failed. Try again.'])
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
    <Sheet title="Resume" action={<TextButton onClick={onPaste}>Paste the text instead</TextButton>}>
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
          {uploading ? 'Reading your resume…' : 'Choose a resume: PDF or Word'}
        </span>
        <span className="text-sm text-ink-soft">
          or drop it here. Up to {RESUME_FILE_BYTES / (1024 * 1024)} MB; a PDF up to {RESUME_PAGES} pages, with selectable text.
        </span>
      </label>
      <ErrorList messages={errors} />
    </Sheet>
  )
}

function PasteForm({ onSaved, onCancel }: { onSaved: (resume: Resume) => void; onCancel: () => void }) {
  const [text, setText] = useState('')
  const [saving, setSaving] = useState(false)
  const [errors, setErrors] = useState<string[]>([])

  async function save() {
    if (saving) return
    if (text.trim().length < RESUME_TEXT_MIN_LENGTH) {
      setErrors([`Paste at least ${RESUME_TEXT_MIN_LENGTH} characters of the resume.`])
      return
    }

    setSaving(true)
    setErrors([])
    try {
      onSaved(await pasteResume(text))
    } catch (error) {
      setErrors(error instanceof ApiError ? error.messages : ['The text could not be saved. Try again.'])
      setSaving(false)
    }
  }

  return (
    <Sheet title="Resume" action={<TextButton onClick={onCancel}>Upload a file instead</TextButton>}>
      {/* Not a form of its own: the sheet sits inside the page's comparison form, and a
          form inside a form would submit that one instead. */}
      <div>
        <label htmlFor="resume-text" className="block text-sm font-medium">
          Resume text
        </label>
        <p id="resume-hint" className="mt-1 text-sm text-ink-soft">
          Keep one item per line, as in the document: the report quotes the lines that prove each requirement.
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
            {text.length.toLocaleString('en')} of {RESUME_TEXT_MAX_LENGTH.toLocaleString('en')} characters
          </p>
          <button
            type="button"
            onClick={() => void save()}
            disabled={saving}
            className="cursor-pointer rounded-sm border border-ink bg-marker px-5 py-2 font-medium hover:bg-marker-deep disabled:cursor-default disabled:opacity-60"
          >
            {saving ? 'Saving…' : 'Use this text'}
          </button>
        </div>
        <ErrorList messages={errors} />
      </div>
    </Sheet>
  )
}
