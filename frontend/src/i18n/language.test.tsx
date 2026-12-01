// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { requirement } from '../test/dom.ts'
import { StillToProve } from '../components/StillToProve.tsx'
import { headline } from '../report.ts'
import { initialLanguage } from './language.ts'
import { LanguageProvider, LanguageToggle } from './LanguageProvider.tsx'
import { uk, ukPlural } from './messages.ts'

describe('the interface language', () => {
  it('chooses among the three Ukrainian forms by the number', () => {
    const form = (n: number) => ukPlural(n, 'вимога', 'вимоги', 'вимог')
    expect([1, 2, 4, 5, 11, 12, 14, 21, 22, 25, 101, 111].map(form)).toEqual([
      'вимога', 'вимоги', 'вимоги', 'вимог', 'вимог', 'вимог', 'вимог', 'вимога', 'вимоги', 'вимог', 'вимога', 'вимог',
    ])
    expect(headline([requirement({ id: 'R1' }), requirement({ id: 'R2', status: 'missing' })], undefined, uk)).toBe(
      'Доведено 1 з 2 вимог',
    )
  })

  it('starts in the stored choice, else in Ukrainian for a Ukrainian browser, else in English', () => {
    localStorage.setItem('prooffit.language', 'en')
    expect(initialLanguage(localStorage, ['uk-UA'])).toBe('en')

    localStorage.removeItem('prooffit.language')
    expect(initialLanguage(localStorage, ['uk-UA', 'en'])).toBe('uk')
    expect(initialLanguage(localStorage, ['en-GB', 'pl'])).toBe('en')
  })

  it('switches the page between English and Ukrainian, and keeps the choice', async () => {
    render(
      <LanguageProvider>
        <LanguageToggle />
        <StillToProve requirements={[requirement({ status: 'missing' })]} onSelect={() => {}} />
      </LanguageProvider>,
    )
    expect(screen.getByRole('heading', { name: 'Still to prove' })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: /Перемкнути на українську/ }))

    expect(screen.getByRole('heading', { name: 'Ще треба довести' })).toBeInTheDocument()
    expect(document.documentElement.lang).toBe('uk')
    expect(localStorage.getItem('prooffit.language')).toBe('uk')
    expect(screen.getByRole('button', { name: /Switch to English/ })).toHaveTextContent('EN')
  })
})
