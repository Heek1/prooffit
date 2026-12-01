import { useState } from 'react'
import { useLanguage } from '../i18n/language.ts'
import { nextTheme, readTheme, saveTheme, type ThemeChoice } from '../theme.ts'

/** One button that steps through the system's theme, light and dark. */
export function ThemeToggle() {
  const [choice, setChoice] = useState<ThemeChoice>(() => readTheme())
  const { t } = useLanguage()
  const label = t.shell.themes[choice]

  return (
    <button
      type="button"
      onClick={() => {
        const next = nextTheme(choice)
        saveTheme(next)
        setChoice(next)
      }}
      aria-label={t.shell.themeLabel(label)}
      className="flex cursor-pointer items-center gap-1.5 rounded-sm border border-field px-2.5 py-1 text-sm font-medium hover:border-ink print:hidden"
    >
      <Icon choice={choice} />
      {label}
    </button>
  )
}

function Icon({ choice }: { choice: ThemeChoice }) {
  return (
    <svg viewBox="0 0 16 16" className="h-4 w-4" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.5">
      {choice === 'light' && (
        <>
          <circle cx="8" cy="8" r="3" />
          <path d="M8 1.5v1.5M8 13v1.5M1.5 8H3M13 8h1.5M3.4 3.4l1 1M11.6 11.6l1 1M3.4 12.6l1-1M11.6 4.4l1-1" />
        </>
      )}
      {choice === 'dark' && <path d="M13.5 9.5A5.5 5.5 0 0 1 6.5 2.5a5.5 5.5 0 1 0 7 7Z" />}
      {choice === 'system' && (
        <>
          <circle cx="8" cy="8" r="5.5" />
          <path d="M8 2.5v11A5.5 5.5 0 0 0 8 2.5Z" fill="currentColor" />
        </>
      )}
    </svg>
  )
}
