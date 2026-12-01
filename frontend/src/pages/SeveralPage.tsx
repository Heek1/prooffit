import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError, createAnalysis, createVacancy, type Resume } from '../api.ts'
import { PageShell } from '../components/PageShell.tsx'
import { ResumeSheet } from '../components/ResumeSheet.tsx'
import { ErrorList, TextButton } from '../components/Sheet.tsx'
import { VacancySheet, type VacancyDraft } from '../components/VacancySheet.tsx'
import { remember } from '../history.ts'
import { useLanguage } from '../i18n/language.ts'
import { VACANCY_TEXT_MIN_LENGTH } from '../limits.ts'

/** The server allows ten comparisons in ten minutes; five leaves room to compare again. */
export const MAX_VACANCIES = 5

const empty = (): VacancyDraft => ({ title: '', text: '' })

const isBlank = (draft: VacancyDraft) => draft.title.trim() === '' && draft.text.trim() === ''

/** One resume against several vacancies: each is compared on its own, then ranked on one page. */
export function SeveralPage() {
  const navigate = useNavigate()
  const { t } = useLanguage()
  const [resume, setResume] = useState<Resume | null>(null)
  const [vacancies, setVacancies] = useState<VacancyDraft[]>([empty(), empty()])
  const [gitHubLogin, setGitHubLogin] = useState('')
  const [busy, setBusy] = useState(false)
  const [errors, setErrors] = useState<string[]>([])

  const update = (index: number, draft: VacancyDraft) =>
    setVacancies((all) => all.map((current, i) => (i === index ? draft : current)))

  async function compare(event: FormEvent) {
    event.preventDefault()
    if (busy) return

    // A sheet left empty is simply not used; one half filled in is a mistake to point out.
    const filled = vacancies.map((draft, index) => ({ draft, number: index + 1 })).filter(({ draft }) => !isBlank(draft))
    const missing = [
      !resume && t.compare.needResume,
      filled.length < 2 && t.several.needTwo,
      ...filled.flatMap(({ draft, number }) => [
        !draft.title.trim() && t.several.needTitle(number),
        draft.text.trim().length < VACANCY_TEXT_MIN_LENGTH && t.several.needText(number, VACANCY_TEXT_MIN_LENGTH),
      ]),
    ].filter((message): message is string => Boolean(message))
    if (missing.length > 0 || !resume) {
      setErrors(missing)
      return
    }

    setBusy(true)
    setErrors([])
    const started: string[] = []
    try {
      for (const { draft } of filled) {
        const saved = await createVacancy(draft)
        const analysis = await createAnalysis({ resumeId: resume.id, vacancyId: saved.id, gitHubLogin: gitHubLogin.trim() || null })
        remember({ id: analysis.id, title: saved.title, createdAt: analysis.createdAt, score: null })
        started.push(analysis.id)
      }
      await navigate(`/shortlist?ids=${started.join(',')}`)
    } catch (error) {
      const messages = error instanceof ApiError ? error.messages : [t.compare.failed]
      // The comparisons already started are not lost: they open with the rest left out.
      if (started.length > 0) {
        await navigate(`/shortlist?ids=${started.join(',')}`, { state: { notice: messages.join(' ') } })
        return
      }
      setErrors(messages)
      setBusy(false)
    }
  }

  return (
    <PageShell>
      <main className="mt-10">
        <h1 className="text-3xl leading-tight font-medium tracking-tight text-balance sm:text-4xl">
          {t.several.title}
        </h1>
        <p className="mt-3 max-w-[64ch] text-ink-soft">
          {t.several.introBefore(MAX_VACANCIES)}
          <Link to="/" className="font-medium text-ink underline underline-offset-4 hover:decoration-2">
            {t.several.introLink}
          </Link>
          .
        </p>

        <form onSubmit={compare} noValidate className="mt-8">
          <div className="grid items-start gap-4 lg:grid-cols-2">
            <div className="lg:sticky lg:top-6">
              <ResumeSheet resume={resume} onChange={setResume} />
            </div>
            <div className="space-y-4">
              {vacancies.map((draft, index) => (
                <VacancySheet
                  // The list only grows at the end and shrinks by removal, so the index is stable enough.
                  key={index}
                  title={t.vacancy.numbered(index + 1)}
                  draft={draft}
                  onChange={(next) => update(index, next)}
                  action={
                    vacancies.length > 2 ? (
                      <TextButton onClick={() => setVacancies((all) => all.filter((_, i) => i !== index))}>
                        {t.several.remove}
                      </TextButton>
                    ) : undefined
                  }
                />
              ))}
              {vacancies.length < MAX_VACANCIES && (
                <button
                  type="button"
                  onClick={() => setVacancies((all) => [...all, empty()])}
                  className="w-full cursor-pointer rounded-sm border-2 border-dashed border-field px-4 py-3 font-medium hover:border-ink"
                >
                  {t.several.add}
                </button>
              )}
            </div>
          </div>

          <div className="mt-6 flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
            <div className="max-w-sm grow">
              <label htmlFor="github-login" className="block text-sm font-medium">
                {t.compare.gitHub} <span className="font-normal text-ink-soft">{t.compare.optional}</span>
              </label>
              <input
                id="github-login"
                value={gitHubLogin}
                onChange={(event) => setGitHubLogin(event.target.value)}
                autoCapitalize="none"
                autoCorrect="off"
                spellCheck={false}
                className="mt-1 block w-full rounded-sm border border-field bg-input px-3 py-2 hover:border-ink"
              />
            </div>
            <button
              type="submit"
              disabled={busy}
              className="shrink-0 cursor-pointer rounded-sm border-[1.5px] border-ink bg-marker px-7 py-3.5 text-lg font-medium shadow-edge hover:bg-marker-deep active:translate-y-[3px] active:shadow-none disabled:cursor-default disabled:opacity-60"
            >
              {busy ? t.compare.starting : t.several.compare}
            </button>
          </div>
          <ErrorList messages={errors} />
        </form>
      </main>
    </PageShell>
  )
}
