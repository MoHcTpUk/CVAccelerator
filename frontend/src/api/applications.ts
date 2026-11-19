import { deleteResource, getJson, patchJson, postJson, send } from './client'
import type {
  ApplicationDto,
  CreateApplicationRequest,
  CreateApplicationResponse,
  UpdateApplicationRequest,
} from './types'

/** Records the succeeded job's CV as sent («Отправлено»), with the comment if given. */
export function createApplication(request: CreateApplicationRequest): Promise<CreateApplicationResponse> {
  return postJson<CreateApplicationResponse>('/api/applications', request)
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

/** Changes the comment, color, favorite, rejection or answer mark; returns the updated application (without the vacancy text). */
export function updateApplication(id: number, changes: UpdateApplicationRequest): Promise<ApplicationDto> {
  return patchJson<ApplicationDto>(`/api/applications/${id}`, changes)
}

export function deleteApplication(id: number): Promise<void> {
  return deleteResource(`/api/applications/${id}`)
}

/**
 * Uploads a CV into the application: a PDF replaces its PDF (and file name), a JSON file its final CV JSON.
 * Returns the updated application (without the vacancy text).
 */
export async function uploadApplicationCv(id: number, file: File): Promise<ApplicationDto> {
  const isPdf = file.type === 'application/pdf' || file.name.toLowerCase().endsWith('.pdf')
  const path = isPdf
    ? `/api/applications/${id}/pdf?fileName=${encodeURIComponent(file.name)}`
    : `/api/applications/${id}/cv`
  const response = await send(path, {
    method: 'PUT',
    headers: { Accept: 'application/json', 'Content-Type': isPdf ? 'application/pdf' : 'application/json' },
    body: file,
  })
  return (await response.json()) as ApplicationDto
}
