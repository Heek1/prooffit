// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { requirement } from '../test/dom.ts'
import { InterimVerdicts } from './InterimVerdicts.tsx'

describe('the verdicts so far', () => {
  it('lists the requirements judged with their verdict, then those still waiting', () => {
    render(
      <InterimVerdicts
        interim={{
          judged: [requirement({ id: 'R1', text: 'Docker' }), requirement({ id: 'R2', text: 'Kafka', status: 'missing' })],
          pending: [{ id: 'R3', text: 'Kubernetes', importance: 'niceToHave' }],
        }}
      />,
    )

    const rows = screen.getAllByRole('listitem').map((row) => row.textContent)
    expect(rows).toEqual(['DockerProven', 'KafkaNo evidence', 'KubernetesWaiting'])
    expect(screen.getByRole('heading', { name: 'Verdicts so far' })).toBeInTheDocument()
  })
})
