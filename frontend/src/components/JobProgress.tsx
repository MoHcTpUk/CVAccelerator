import { useEffect, useState } from 'react'
import type { JobDto, JobStatus, StepStatus } from '../api/types'
import { formatDuration } from '../lib/format'
import { stepLabel } from '../lib/stepLabels'

const stepIcons: Record<StepStatus, { icon: string; label: string }> = {
  Pending: { icon: '○', label: 'Ожидание' },
  Running: { icon: '◐', label: 'Выполняется' },
  Succeeded: { icon: '✓', label: 'Готово' },
  Failed: { icon: '✕', label: 'Ошибка' },
}

const jobLabels: Record<JobStatus, string> = {
  Queued: 'В очереди',
  Running: 'Выполняется',
  AwaitingReview: 'Ожидает проверки',
  Succeeded: 'Готово',
  Failed: 'Ошибка',
}

/** Current time, re-read every second while `active` so running durations keep counting. */
function useNow(active: boolean): number {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    if (!active) return
    const timer = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(timer)
  }, [active])
  return now
}

export function JobProgress({ job }: { job: JobDto }) {
  const now = useNow(job.status === 'Queued' || job.status === 'Running')
  const total = formatDuration(job.startedAt ?? job.createdAt, job.finishedAt, now)

  return (
    <section className="panel" aria-label="Прогресс">
      <div className="panel-header">
        <h2>Прогресс</h2>
        <span className={`badge status-${job.status.toLowerCase()}`}>{jobLabels[job.status]}</span>
        {total && <span className="hint">Общее время: {total}</span>}
      </div>
      <ol className="steps">
        {job.steps.map(step => {
          const { icon, label } = stepIcons[step.status]
          const duration = formatDuration(step.startedAt, step.finishedAt, now)
          return (
            <li key={step.name} className={`step status-${step.status.toLowerCase()}`}>
              <span className="step-icon" role="img" aria-label={label} title={label}>
                {icon}
              </span>
              <div className="step-body">
                <div className="step-title">
                  <span>{stepLabel(step.name)}</span>
                  {duration && <span className="hint">{duration}</span>}
                </div>
                {step.message && <div className="step-message">{step.message}</div>}
              </div>
            </li>
          )
        })}
      </ol>
    </section>
  )
}
