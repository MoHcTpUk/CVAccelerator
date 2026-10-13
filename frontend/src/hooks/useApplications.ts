import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { createApplication, deleteApplication, getApplication, listApplications } from '../api/applications'

const APPLICATIONS_KEY = ['applications']

export function useApplications() {
  return useQuery({ queryKey: APPLICATIONS_KEY, queryFn: ({ signal }) => listApplications(signal) })
}

/** Vacancy text and the rest of one application; loaded only when `enabled`. */
export function useApplication(id: number, enabled: boolean) {
  return useQuery({ queryKey: [...APPLICATIONS_KEY, id], queryFn: ({ signal }) => getApplication(id, signal), enabled })
}

/** Marks the job's CV as sent; the job is refetched to show its `applicationId`. */
export function useSubmitApplication() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (jobId: string) => createApplication(jobId),
    onSuccess: (_, jobId) => {
      void client.invalidateQueries({ queryKey: ['job', jobId] })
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
