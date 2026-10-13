import { deleteResource, getJson, postJson } from './client'
import type { ApplicationDto, CreateApplicationResponse } from './types'

/** Records the succeeded job's CV as sent («Отправлено»). */
export function createApplication(jobId: string): Promise<CreateApplicationResponse> {
  return postJson<CreateApplicationResponse>('/api/applications', { jobId })
}

/** The whole history as a CSV file (comma-separated), served as an attachment. */
export const applicationsExportUrl = '/api/applications/export'

export function listApplications(signal?: AbortSignal): Promise<ApplicationDto[]> {
  return getJson<ApplicationDto[]>('/api/applications', signal)
}

/** One application with its vacancy text. */
export function getApplication(id: number, signal?: AbortSignal): Promise<ApplicationDto> {
  return getJson<ApplicationDto>(`/api/applications/${id}`, signal)
}

export function deleteApplication(id: number): Promise<void> {
  return deleteResource(`/api/applications/${id}`)
}
