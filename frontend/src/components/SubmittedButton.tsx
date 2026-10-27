import type { JobStatus } from '../api/types'
import { playSent } from '../lib/sounds'

interface Props {
  jobStatus: JobStatus | null
  /** Set once the job's CV is recorded in the history. */
  applicationId: number | null
  submitting: boolean
  onClick: () => void
}

/** «Отправлено» records a ready CV in the history; enabled once per succeeded job. */
export function SubmittedButton({ jobStatus, applicationId, submitting, onClick }: Props) {
  const submitted = applicationId !== null
  return (
    <button
      type="button"
      className="button success"
      disabled={jobStatus !== 'Succeeded' || submitted || submitting}
      title={submitted ? 'CV записано в историю подач' : 'Записать CV в историю подач'}
      onClick={() => {
        playSent()
        onClick()
      }}
    >
      {submitted ? 'Отправлено ✓' : submitting ? 'Отправлено…' : 'Отправлено'}
    </button>
  )
}
