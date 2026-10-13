import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { SubmittedButton } from './SubmittedButton'

describe('SubmittedButton', () => {
  it('is enabled for a succeeded job not yet sent', async () => {
    const onClick = vi.fn()
    render(<SubmittedButton jobStatus="Succeeded" applicationId={null} submitting={false} onClick={onClick} />)

    await userEvent.click(screen.getByRole('button', { name: 'Отправлено' }))
    expect(onClick).toHaveBeenCalledOnce()
  })

  it.each([null, 'Queued', 'Running', 'AwaitingReview', 'Failed', 'Cancelled'] as const)('is disabled when the job is %s', jobStatus => {
    render(<SubmittedButton jobStatus={jobStatus} applicationId={null} submitting={false} onClick={() => {}} />)
    expect(screen.getByRole('button')).toBeDisabled()
  })

  it('shows a sent job as done', () => {
    render(<SubmittedButton jobStatus="Succeeded" applicationId={7} submitting={false} onClick={() => {}} />)
    expect(screen.getByRole('button', { name: 'Отправлено ✓' })).toBeDisabled()
  })
})
