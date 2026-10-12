import type { ReactNode } from 'react'
import type { JobStepDto } from '../api/types'
import { formatDuration } from '../lib/format'
import { stepIcons } from '../lib/pipeline'
import { stepLabel } from '../lib/stepLabels'

interface Props {
  step: JobStepDto
  now: number
  children?: ReactNode
}

/** Header of a step tab: name, status, duration and the latest progress message, then the step's own content. */
export function StepPanel({ step, now, children }: Props) {
  const duration = formatDuration(step.startedAt, step.finishedAt, now)
  return (
    <>
      <div className="panel-header">
        <h2>{stepLabel(step.name)}</h2>
        <span className={`badge status-${step.status.toLowerCase()}`}>{stepIcons[step.status].label}</span>
        {duration && <span className="hint">{duration}</span>}
      </div>
      {step.message && <p className="step-message">{step.message}</p>}
      {children}
    </>
  )
}
