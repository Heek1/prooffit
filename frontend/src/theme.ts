/**
 * The colour theme: the system's choice by default, or light or dark when the visitor picks
 * one. The choice is a convenience kept in this browser only; public/theme.js applies it
 * before the first paint, and this module applies changes after that.
 */
export type ThemeChoice = 'system' | 'light' | 'dark'

const KEY = 'prooffit.theme'

export function readTheme(storage: Storage | undefined = safeStorage()): ThemeChoice {
  try {
    const stored = storage?.getItem(KEY)
    return stored === 'light' || stored === 'dark' ? stored : 'system'
  } catch {
    return 'system'
  }
}

export function saveTheme(choice: ThemeChoice, storage: Storage | undefined = safeStorage()): void {
  try {
    if (choice === 'system') storage?.removeItem(KEY)
    else storage?.setItem(KEY, choice)
  } catch {
    // A private window or blocked storage: the choice lasts for this page only.
  }
  applyTheme(choice)
}

/** The system's choice is the absence of data-theme; the stylesheet then follows prefers-color-scheme. */
export function applyTheme(choice: ThemeChoice, root: HTMLElement = document.documentElement): void {
  if (choice === 'system') delete root.dataset.theme
  else root.dataset.theme = choice
}

/** The order the toggle steps through. */
export function nextTheme(choice: ThemeChoice): ThemeChoice {
  return choice === 'system' ? 'light' : choice === 'light' ? 'dark' : 'system'
}

function safeStorage(): Storage | undefined {
  try {
    return window.localStorage
  } catch {
    return undefined
  }
}
