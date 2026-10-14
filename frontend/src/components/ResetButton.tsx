import type { JobStatus } from '../api/types'

interface Props {
  jobStatus: JobStatus | null
  /** Something was entered or a job is shown, so there is something to clear. */
  dirty: boolean
  onClick: () => void
}

/** «Сброс» clears the vacancy and the shown job to start over; a job in progress is cancelled first. */
export function ResetButton({ jobStatus, dirty, onClick }: Props) {
  const active = jobStatus === 'Queued' || jobStatus === 'Running' || jobStatus === 'AwaitingReview'
  return (
    <button
      type="button"
      className="button secondary"
      disabled={active || !dirty}
      title={active ? 'Сначала отмените текущую адаптацию' : 'Очистить поля и начать адаптацию заново'}
      onClick={onClick}
    >
      Сброс
    </button>
  )
}
