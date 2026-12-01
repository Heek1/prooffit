import { useEffect, useState, type ReactNode } from 'react'
import { initialLanguage, LANGUAGE_KEY, LanguageContext, MESSAGES, safeStorage, useLanguage, type Language } from './language.ts'

export function LanguageProvider({ children }: { children: ReactNode }) {
  const [language, setLanguage] = useState<Language>(() => initialLanguage())

  // Screen readers and hyphenation follow the page's language.
  useEffect(() => {
    document.documentElement.lang = language
  }, [language])

  function choose(next: Language) {
    try {
      safeStorage()?.setItem(LANGUAGE_KEY, next)
    } catch {
      // The choice lasts for this page only.
    }
    setLanguage(next)
  }

  return <LanguageContext value={{ language, t: MESSAGES[language], setLanguage: choose }}>{children}</LanguageContext>
}

/** Switches between the two languages; it is labelled in the language it switches to. */
export function LanguageToggle() {
  const { language, t, setLanguage } = useLanguage()
  return (
    <button
      type="button"
      lang={language === 'en' ? 'uk' : 'en'}
      aria-label={t.shell.languageLabel}
      onClick={() => setLanguage(language === 'en' ? 'uk' : 'en')}
      className="cursor-pointer rounded-sm border border-field px-2.5 py-1 text-sm font-medium hover:border-ink print:hidden"
    >
      {language === 'en' ? 'УК' : 'EN'}
    </button>
  )
}
