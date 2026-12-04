import { getBlob, getJson, postJson } from './client'
import type { CreateJobRequest, CreateJobResponse, JobDto, JobReviewDto } from './types'

export function createJob(request: CreateJobRequest): Promise<CreateJobResponse> {
  return postJson<CreateJobResponse>('/api/jobs', request)
}

export function getJob(jobId: string, signal?: AbortSignal): Promise<JobDto> {
  return getJson<JobDto>(`/api/jobs/${encodeURIComponent(jobId)}`, signal)
}

export function getPdf(pdfUrl: string, signal?: AbortSignal): Promise<Blob> {
  return getBlob(pdfUrl, signal)
}

export function getReview(reviewUrl: string, signal?: AbortSignal): Promise<JobReviewDto> {
  return getJson<JobReviewDto>(reviewUrl, signal)
}

/** Approves the (possibly edited) CV: the job is queued again and continues with LaTeX and PDF. */
export function approveJob(jobId: string, cv: unknown): Promise<CreateJobResponse> {
  return postJson<CreateJobResponse>(`/api/jobs/${encodeURIComponent(jobId)}/approve`, { cv })
}

/** Sends the CV as the user left it, with the «Описание правок»: an agent refines it and the job goes back to the review. */
export function refineJob(jobId: string, cv: unknown, instructions: string): Promise<CreateJobResponse> {
  return postJson<CreateJobResponse>(`/api/jobs/${encodeURIComponent(jobId)}/refine`, { cv, instructions })
}

/**
 * Confirms the choice of vacancy skills (`selected` and `excluded` out of the extracted ones): the job continues with
 * the adaptation.
 */
export function selectSkills(jobId: string, selected: string[], excluded: string[]): Promise<CreateJobResponse> {
  return postJson<CreateJobResponse>(`/api/jobs/${encodeURIComponent(jobId)}/skills`, { selected, excluded })
}

/** Stops a queued, running or paused job; it ends Cancelled. */
export function cancelJob(jobId: string): Promise<CreateJobResponse> {
  return postJson<CreateJobResponse>(`/api/jobs/${encodeURIComponent(jobId)}/cancel`, {})
}
