// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it } from 'vitest'
import '../test/dom.ts'
import { readTheme } from '../theme.ts'
import { ThemeToggle } from './ThemeToggle.tsx'

describe('the theme toggle', () => {
  beforeEach(() => {
    delete document.documentElement.dataset.theme
  })

  it('follows the system until a theme is chosen, then steps through light, dark and back', async () => {
    render(<ThemeToggle />)
    const button = screen.getByRole('button', { name: /Colour theme: Auto/ })
    expect(document.documentElement.dataset.theme).toBeUndefined()

    await userEvent.click(button)
    expect(document.documentElement.dataset.theme).toBe('light')
    expect(readTheme()).toBe('light')

    await userEvent.click(button)
    expect(document.documentElement.dataset.theme).toBe('dark')
    expect(screen.getByRole('button', { name: /Colour theme: Dark/ })).toBeInTheDocument()

    await userEvent.click(button)
    expect(document.documentElement.dataset.theme).toBeUndefined()
    expect(readTheme()).toBe('system')
  })

  it('starts from the choice kept in this browser', () => {
    localStorage.setItem('prooffit.theme', 'dark')

    render(<ThemeToggle />)

    expect(screen.getByRole('button', { name: /Colour theme: Dark/ })).toBeInTheDocument()
  })

  it('treats an unknown stored value as the system theme', () => {
    localStorage.setItem('prooffit.theme', 'purple')

    expect(readTheme()).toBe('system')
  })
})
