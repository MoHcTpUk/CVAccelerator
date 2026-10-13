import type { JobStatus } from '../api/types'

export interface AdaptConditions {
  vacancyText: string
  /** The optional vacancy link is empty or a valid http(s) URL. */
  vacancyUrlValid: boolean
  cvValid: boolean
  agentId: string | null
  modelId: string | null
  submitting: boolean
  jobStatus: JobStatus | null
}

/** «Адаптировать» is enabled only when everything is filled in and no job is in flight. */
export function canAdapt(c: AdaptConditions): boolean {
  return (
    c.vacancyText.trim() !== '' &&
    c.vacancyUrlValid &&
    c.cvValid &&
    !!c.agentId &&
    !!c.modelId &&
    !c.submitting &&
    c.jobStatus !== 'Queued' &&
    c.jobStatus !== 'Running'
  )
}
