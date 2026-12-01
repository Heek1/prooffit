import { createContext, useContext } from 'react'
import { en, uk, type Messages } from './messages.ts'

export type Language = 'en' | 'uk'

export const LANGUAGE_KEY = 'prooffit.language'
export const MESSAGES: Record<Language, Messages> = { en, uk }

export type LanguageState = { language: Language; t: Messages; setLanguage: (language: Language) => void }

// Outside a provider (in most component tests) the interface is English.
export const LanguageContext = createContext<LanguageState>({ language: 'en', t: en, setLanguage: () => {} })

export function useLanguage(): LanguageState {
  return useContext(LanguageContext)
}

/** The interface language: the visitor's choice, or else Ukrainian for a browser set to it. */
export function initialLanguage(
  storage: Storage | undefined = safeStorage(),
  browser: readonly string[] = navigator.languages ?? [],
): Language {
  try {
    const stored = storage?.getItem(LANGUAGE_KEY)
    if (stored === 'en' || stored === 'uk') return stored
  } catch {
    // Storage is blocked: fall back to the browser's languages.
  }
  return browser.some((tag) => tag.toLowerCase().startsWith('uk')) ? 'uk' : 'en'
}

export function safeStorage(): Storage | undefined {
  try {
    return window.localStorage
  } catch {
    return undefined
  }
}
