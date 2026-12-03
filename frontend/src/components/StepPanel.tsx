import type { ReactNode } from 'react'
import type { JobStepDto } from '../api/types'
import { formatDuration } from '../lib/format'
import { stepIcons } from '../lib/pipeline'
import { stepLabel } from '../lib/stepLabels'
import { StepSummary } from './StepSummary'

interface Props {
  step: JobStepDto
  /** The job keeps the CV to one A4 page; names the PDF step. */
  onePage: boolean
  /** The job's limit of visible characters, named by the compression step. */
  lengthLimit?: number | null
  now: number
  /** The «Описание правок» an agent works on now; shown instead of the report of the review step. */
  refinementPrompt?: string | null
  /** Shown at the right end of the header. */
  headerAside?: ReactNode
  children?: ReactNode
}

const downloadLabels: Record<string, string> = {
  json: 'Скачать CV (JSON)',
  tex: 'Скачать LaTeX',
  pdf: 'Скачать PDF',
}

function downloadLabel(fileName: string) {
  return downloadLabels[fileName.split('.').at(-1)?.toLowerCase() ?? ''] ?? 'Скачать'
}

/**
 * Header of a step tab: name, status, duration, the step's result for download, the latest progress message and the
 * step's report of what it did, then the step's own content.
 */
export function StepPanel({ step, onePage, lengthLimit = null, now, refinementPrompt, headerAside, children }: Props) {
  const duration = formatDuration(step.startedAt, step.finishedAt, now)
  return (
    <>
      <div className="panel-header">
        <h2>{stepLabel(step.name, onePage, lengthLimit)}</h2>
        <span className={`badge status-${step.status.toLowerCase()}`}>{stepIcons[step.status].label}</span>
        {duration && <span className="hint">{duration}</span>}
        {headerAside}
        {step.artifactUrl && step.artifactFileName && (
          // The server sends the file as an attachment; `download` keeps the browser on the page meanwhile.
          <a className="button secondary" href={step.artifactUrl} download={step.artifactFileName} title={step.artifactFileName}>
            {downloadLabel(step.artifactFileName)}
          </a>
        )}
      </div>
      {step.message && <p className="step-message">{step.message}</p>}
      {step.name === 'review' && refinementPrompt ? (
        <section className="step-summary" aria-label="Описание правок">
          <h3>Описание правок</h3>
          <p className="refinement-prompt">{refinementPrompt}</p>
        </section>
      ) : (
        step.summary && <StepSummary text={step.summary} />
      )}
      {children}
    </>
  )
}
