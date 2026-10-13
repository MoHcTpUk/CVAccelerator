import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { AdaptConditions } from '../lib/adaptConditions'
import { AdaptButton } from './AdaptButton'

const ready: AdaptConditions = {
  vacancyText: 'Senior .NET Engineer',
  vacancyUrlValid: true,
  cvValid: true,
  agentId: 'claude',
  modelId: 'claude-haiku-4-5',
  submitting: false,
  jobStatus: null,
}

const button = () => screen.getByRole('button', { name: /Адаптировать/ })

describe('AdaptButton', () => {
  it('is enabled when everything is ready and calls onClick', async () => {
    const onClick = vi.fn()
    render(<AdaptButton {...ready} onClick={onClick} />)

    expect(button()).toBeEnabled()
    await userEvent.click(button())
    expect(onClick).toHaveBeenCalledOnce()
  })

  it.each<[string, Partial<AdaptConditions>]>([
    ['empty vacancy', { vacancyText: '' }],
    ['whitespace vacancy', { vacancyText: '   \n' }],
    ['invalid vacancy link', { vacancyUrlValid: false }],
    ['invalid CV', { cvValid: false }],
    ['no agent', { agentId: null }],
    ['no model', { modelId: null }],
    ['submitting', { submitting: true }],
    ['job queued', { jobStatus: 'Queued' }],
    ['job running', { jobStatus: 'Running' }],
  ])('is disabled: %s', (_, overrides) => {
    render(<AdaptButton {...ready} {...overrides} onClick={() => {}} />)
    expect(button()).toBeDisabled()
  })

  it.each(['Succeeded', 'Failed'] as const)('is enabled again after the job is %s', jobStatus => {
    render(<AdaptButton {...ready} jobStatus={jobStatus} onClick={() => {}} />)
    expect(button()).toBeEnabled()
  })
})
