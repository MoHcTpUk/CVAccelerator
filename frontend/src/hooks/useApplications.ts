import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { createApplication, deleteApplication, getApplication, listApplications, updateApplication } from '../api/applications'
import type { ApplicationDto, CreateApplicationRequest, UpdateApplicationRequest } from '../api/types'

const APPLICATIONS_KEY = ['applications']

/** The whole history; loaded only when `enabled`. */
export function useApplications(enabled = true) {
  return useQuery({ queryKey: APPLICATIONS_KEY, queryFn: ({ signal }) => listApplications(signal), enabled })
}

/** Vacancy text and the rest of one application; loaded only when `enabled`. */
export function useApplication(id: number, enabled: boolean) {
  return useQuery({ queryKey: [...APPLICATIONS_KEY, id], queryFn: ({ signal }) => getApplication(id, signal), enabled })
}

/** Marks the job's CV as sent, with the comment; the job is refetched to show its `applicationId`. */
export function useSubmitApplication() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (request: CreateApplicationRequest) => createApplication(request),
    onSuccess: (_, { jobId }) => {
      void client.invalidateQueries({ queryKey: ['job', jobId] })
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

export function useDeleteApplication() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => deleteApplication(id),
    onSuccess: () => client.invalidateQueries({ queryKey: APPLICATIONS_KEY }),
  })
}
