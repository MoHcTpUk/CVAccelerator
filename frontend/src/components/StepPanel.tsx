import type { ReactNode } from 'react'
import type { JobStepDto } from '../api/types'
import { formatDuration } from '../lib/format'
import { stepIcons } from '../lib/pipeline'
import { stepLabel } from '../lib/stepLabels'
import { StepSummary } from './StepSummary'

interface Props {
  step: JobStepDto
  now: number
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
export function StepPanel({ step, now, children }: Props) {
  const duration = formatDuration(step.startedAt, step.finishedAt, now)
  return (
    <>
      <div className="panel-header">
        <h2>{stepLabel(step.name)}</h2>
        <span className={`badge status-${step.status.toLowerCase()}`}>{stepIcons[step.status].label}</span>
        {duration && <span className="hint">{duration}</span>}
        {step.artifactUrl && step.artifactFileName && (
          // The server sends the file as an attachment; `download` keeps the browser on the page meanwhile.
          <a className="button secondary" href={step.artifactUrl} download={step.artifactFileName} title={step.artifactFileName}>
            {downloadLabel(step.artifactFileName)}
          </a>
        )}
      </div>
      {step.message && <p className="step-message">{step.message}</p>}
      {step.summary && <StepSummary text={step.summary} />}
      {children}
    </>
  )
}
