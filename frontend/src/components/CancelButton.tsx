import type { JobStatus } from '../api/types'

interface Props {
  jobStatus: JobStatus | null
  /** The cancel request is sent (or accepted) and the job has not stopped yet. */
  cancelling: boolean
  onClick: () => void
}

/** «Отмена» is enabled while the job is queued, running or waiting for review. */
export function CancelButton({ jobStatus, cancelling, onClick }: Props) {
  const active = jobStatus === 'Queued' || jobStatus === 'Running' || jobStatus === 'AwaitingReview'
  return (
    <button type="button" className="button danger" disabled={!active || cancelling} onClick={onClick}>
      {cancelling ? 'Отмена…' : 'Отмена'}
    </button>
  )
}
