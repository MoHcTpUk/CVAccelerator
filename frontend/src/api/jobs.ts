import { getBlob, getJson, postJson } from './client'
import type { CreateJobRequest, CreateJobResponse, JobDto } from './types'

export function createJob(request: CreateJobRequest): Promise<CreateJobResponse> {
  return postJson<CreateJobResponse>('/api/jobs', request)
}

export function getJob(jobId: string, signal?: AbortSignal): Promise<JobDto> {
  return getJson<JobDto>(`/api/jobs/${encodeURIComponent(jobId)}`, signal)
}

export function getPdf(pdfUrl: string, signal?: AbortSignal): Promise<Blob> {
  return getBlob(pdfUrl, signal)
}
