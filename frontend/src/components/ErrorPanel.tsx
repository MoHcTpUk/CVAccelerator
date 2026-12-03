import type { ApiError } from '../api/client'
import type { JobErrorDto } from '../api/types'
import { stepLabel } from '../lib/stepLabels'

interface Props {
  jobError?: JobErrorDto | null
  apiError?: ApiError | null
  /** The failed job keeps the CV to one A4 page; names the PDF step. */
  onePage?: boolean
  lengthLimit?: number | null
}

/** Failed job (step, message, collapsible details) or a failed API call (ProblemDetails title + detail). */
export function ErrorPanel({ jobError, apiError, onePage = true, lengthLimit = null }: Props) {
  if (!jobError && !apiError) return null

  return (
    <section className="panel error-panel" role="alert" aria-label="Ошибка">
      {jobError ? (
        <>
          <h2>Ошибка на шаге «{stepLabel(jobError.step, onePage, lengthLimit)}»</h2>
          <p className="error-message">{jobError.message}</p>
          {jobError.details && (
            <details>
              <summary>Подробности</summary>
              <pre>{jobError.details}</pre>
            </details>
          )}
        </>
      ) : (
        <>
          <h2>{apiError!.problem?.title ?? 'Ошибка запроса'}</h2>
          <p className="error-message">{apiError!.problem?.detail ?? apiError!.message}</p>
        </>
      )}
    </section>
  )
}
