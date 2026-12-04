import { type QueryClient, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { approveJob, getReview, refineJob, selectSkills } from '../api/jobs'
import type { JobDto } from '../api/types'

/** Base and proposed CV of a job that can be reviewed; they do not change, so they are fetched once. */
export function useReview(job: JobDto) {
  const reviewUrl = job.reviewUrl
  return useQuery({
    queryKey: ['review', job.id],
    queryFn: ({ signal }) => getReview(reviewUrl!, signal),
    enabled: reviewUrl !== null,
    staleTime: Infinity,
  })
}

/**
 * The job runs again after a submit and refetches, which resumes its polling. The earlier PDF and review are dropped
 * from the cache, so the new ones are fetched when they show.
 */
function refreshAfterSubmit(client: QueryClient, jobId: string) {
  client.removeQueries({ queryKey: ['pdf', jobId] })
  client.removeQueries({ queryKey: ['review', jobId] })
  return client.invalidateQueries({ queryKey: ['job', jobId] })
}

/** Approves the CV: for a succeeded job the PDF is rebuilt. */
export function useApproveJob(jobId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (cv: unknown) => approveJob(jobId, cv),
    onSuccess: () => refreshAfterSubmit(client, jobId),
  })
}

/** Sends the CV to an agent with the «Описание правок»: the job goes back to the review with the refined CV. */
export function useRefineJob(jobId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ cv, instructions }: { cv: unknown; instructions: string }) => refineJob(jobId, cv, instructions),
    onSuccess: () => refreshAfterSubmit(client, jobId),
  })
}

/** Confirms the choice of vacancy skills: the job continues with the adaptation. */
export function useSelectSkills(jobId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ selected, excluded }: { selected: string[]; excluded: string[] }) =>
      selectSkills(jobId, selected, excluded),
    onSuccess: () => client.invalidateQueries({ queryKey: ['job', jobId] }),
  })
}
