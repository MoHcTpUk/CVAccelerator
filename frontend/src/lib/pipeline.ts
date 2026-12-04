import type { JobDto, JobStatus, JobStepDto, StepStatus } from '../api/types'

/** The first tab: the base CV, shared by all vacancies. */
export const BASE_CV_TAB = 'base-cv'

/** The second tab: the vacancy and the job settings. */
export const INPUT_TAB = 'input'

/** The third tab: the user's extra instructions for the agent, per vacancy. */
export const EXTRA_PROMPT_TAB = 'extra-prompt'

/** The fourth tab: the user's achievements, one tab per job, shared by all vacancies. */
export const ACHIEVEMENTS_TAB = 'achievements'

/** The last tab: the user's comment, saved in the history with «Отправлено». */
export const COMMENT_TAB = 'comment'

/** DOM ids of a step tab and its panel; `scope` tells apart the steps of different vacancies. */
export const tabId = (scope: string, id: string) => `${scope}tab-${id}`
export const panelId = (scope: string, id: string) => `${scope}panel-${id}`

export const stepIcons: Record<StepStatus, { icon: string; label: string }> = {
  Pending: { icon: '○', label: 'Ожидание' },
  Running: { icon: '◐', label: 'Выполняется' },
  Succeeded: { icon: '✓', label: 'Готово' },
  Failed: { icon: '✕', label: 'Ошибка' },
}

export const jobLabels: Record<JobStatus, string> = {
  Queued: 'В очереди',
  Running: 'Выполняется',
  AwaitingSkills: 'Ожидает выбора навыков',
  AwaitingReview: 'Ожидает проверки',
  Succeeded: 'Готово',
  Failed: 'Ошибка',
  Cancelled: 'Отменено',
}

/** Icons of the vacancy tabs; a vacancy without a job shows the `Pending` step icon. */
export const jobIcons: Record<JobStatus, string> = {
  Queued: '◌',
  Running: '◐',
  AwaitingSkills: '!',
  AwaitingReview: '!',
  Succeeded: '✓',
  Failed: '✕',
  Cancelled: '–',
}

/** The job is not over yet: it is queued, running or waits for the user's skill choice or review. */
export const isJobActive = (status: JobStatus | null | undefined) =>
  status === 'Queued' || status === 'Running' || status === 'AwaitingSkills' || status === 'AwaitingReview'
/** Steps shown before any job exists; the real list comes from the server with the job. */
export function plannedSteps(review: boolean): JobStepDto[] {
  return ['extract-keywords', 'adapt', 'compress', ...(review ? ['review'] : []), 'render-latex', 'export-pdf'].map(name => ({
    name,
    status: 'Pending',
    startedAt: null,
    finishedAt: null,
    message: null,
    artifactUrl: null,
    artifactFileName: null,
    summary: null,
  }))
}

/** The step the job is "at": the failed (or cancelled) one, the running one, or the last one once it is done. */
export function focusStep(job: JobDto): string {
  const names = job.steps.map(s => s.name)
  const last = names.at(-1) ?? INPUT_TAB
  if (job.status === 'Failed') {
    const failed = job.error?.step ?? job.steps.find(s => s.status === 'Failed')?.name
    // A job-level failure (e.g. a full queue) belongs to no step.
    return failed && names.includes(failed) ? failed : INPUT_TAB
  }
  if (job.status === 'Cancelled') return job.steps.find(s => s.status === 'Failed')?.name ?? INPUT_TAB
  if (job.status === 'Succeeded') return last
  if (job.currentStep && names.includes(job.currentStep)) return job.currentStep
  return job.steps.find(s => s.status !== 'Succeeded')?.name ?? last
}
