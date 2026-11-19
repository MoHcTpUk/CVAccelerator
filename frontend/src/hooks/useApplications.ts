import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  createApplication,
  deleteApplication,
  getApplication,
  listApplications,
  updateApplication,
  uploadApplicationCv,
} from '../api/applications'
import type { ApplicationDto, CreateApplicationRequest, JobDto, UpdateApplicationRequest } from '../api/types'

/** «Отправлено» with the PDF the browser holds: it goes with the fallback in case the job is gone from the server. */
export interface SubmitApplicationInput extends CreateApplicationRequest {
  pdf?: Blob | null
}

async function toBase64(blob: Blob): Promise<string> {
  const bytes = new Uint8Array(await blob.arrayBuffer())
  let binary = ''
  for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000))
  return btoa(binary)
}

const APPLICATIONS_KEY = ['applications']

/** The whole history; loaded only when `enabled`. */
export function useApplications(enabled = true) {
  return useQuery({ queryKey: APPLICATIONS_KEY, queryFn: ({ signal }) => listApplications(signal), enabled })
}

/** Vacancy text and the rest of one application; loaded only when `enabled`. */
export function useApplication(id: number, enabled: boolean) {
  return useQuery({ queryKey: [...APPLICATIONS_KEY, id], queryFn: ({ signal }) => getApplication(id, signal), enabled })
}

/**
 * Marks the job's CV as sent, with the comment; the job is refetched to show its `applicationId`. When the job is gone
 * from the server, the server records the fallback (with the PDF) instead.
 */
export function useSubmitApplication() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: async ({ pdf, ...request }: SubmitApplicationInput) =>
      createApplication(
        request.fallback && pdf ? { ...request, fallback: { ...request.fallback, pdfBase64: await toBase64(pdf) } } : request,
      ),
    onSuccess: ({ id }, { jobId }) => {
      // Set in place, not refetched: a job gone from the server would answer 404 and the tab would forget it.
      client.setQueryData<JobDto>(['job', jobId], job => job && { ...job, applicationId: id })
      void client.invalidateQueries({ queryKey: APPLICATIONS_KEY })
    },
  })
}

/** Comment, color, favorite, rejection or answer mark; the list shows the change at once and is refetched afterwards. */
export function useUpdateApplication() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, changes }: { id: number; changes: UpdateApplicationRequest }) => updateApplication(id, changes),
    onMutate: async ({ id, changes }) => {
      await client.cancelQueries({ queryKey: APPLICATIONS_KEY, exact: true })
      const previous = client.getQueryData<ApplicationDto[]>(APPLICATIONS_KEY)
      client.setQueryData<ApplicationDto[]>(APPLICATIONS_KEY, list =>
        list?.map(a => (a.id === id ? applyChanges(a, changes) : a)),
      )
      return { previous }
    },
    onError: (_error, _variables, context) => client.setQueryData(APPLICATIONS_KEY, context?.previous),
    onSettled: () => client.invalidateQueries({ queryKey: APPLICATIONS_KEY, exact: true }),
  })
}

/** As the server does: an answer or a rejection also clears the ignored mark. */
function applyChanges(a: ApplicationDto, changes: UpdateApplicationRequest): ApplicationDto {
  return {
    ...a,
    ...(changes.comment !== undefined && { comment: changes.comment.trim() || null }),
    ...(changes.color !== undefined && { color: changes.color || null }),
    ...(changes.isFavorite !== undefined && { isFavorite: changes.isFavorite }),
    ...(changes.isRejected !== undefined && { isRejected: changes.isRejected }),
    ...(changes.isAnswered !== undefined && { isAnswered: changes.isAnswered }),
    ...((changes.isAnswered === true || changes.isRejected === true) && { isIgnored: false }),
  }
}

/** Uploads a PDF or a CV JSON into an application; the list shows the new links once the server answers. */
export function useUploadApplicationCv() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, file }: { id: number; file: File }) => uploadApplicationCv(id, file),
    onSuccess: updated => {
      client.setQueryData<ApplicationDto[]>(APPLICATIONS_KEY, list => list?.map(a => (a.id === updated.id ? updated : a)))
      void client.invalidateQueries({ queryKey: APPLICATIONS_KEY })
    },
  })
}

export function useDeleteApplication() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => deleteApplication(id),
    onSuccess: () => client.invalidateQueries({ queryKey: APPLICATIONS_KEY }),
  })
}
