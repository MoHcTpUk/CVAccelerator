import type { JobStatus } from '../api/types'

export interface AdaptConditions {
  vacancyText: string
  cvValid: boolean
  /** Provider, agent (if the provider has agents) and model are chosen. */
  llmReady: boolean
  submitting: boolean
  jobStatus: JobStatus | null
  /** The shown job succeeded and nothing in the input changed since it was started, so a rerun would repeat it. */
  alreadyGenerated: boolean
}

/** Без текста вакансии кнопка собирает PDF из базового CV без адаптации. */
export function hasVacancy(c: Pick<AdaptConditions, 'vacancyText'>): boolean {
  return c.vacancyText.trim() !== ''
}

/**
 * The start button is enabled when the CV and the provider/agent/model choice are set, no job is in flight and the input differs from
 * the one the last succeeded job was made from; the vacancy is optional.
 */
export function canAdapt(c: AdaptConditions): boolean {
  return (
    c.cvValid &&
    c.llmReady &&
    !c.submitting &&
    c.jobStatus !== 'Queued' &&
    c.jobStatus !== 'Running' &&
    !c.alreadyGenerated
  )
}
