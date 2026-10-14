import type { JobStatus } from '../api/types'

export interface AdaptConditions {
  vacancyText: string
  cvValid: boolean
  agentId: string | null
  modelId: string | null
  submitting: boolean
  jobStatus: JobStatus | null
}

/** Без текста вакансии кнопка собирает PDF из базового CV без адаптации. */
export function hasVacancy(c: Pick<AdaptConditions, 'vacancyText'>): boolean {
  return c.vacancyText.trim() !== ''
}

/** The start button is enabled when the CV, agent and model are set and no job is in flight; the vacancy is optional. */
export function canAdapt(c: AdaptConditions): boolean {
  return (
    c.cvValid &&
    !!c.agentId &&
    !!c.modelId &&
    !c.submitting &&
    c.jobStatus !== 'Queued' &&
    c.jobStatus !== 'Running'
  )
}
