import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { approveJob, getReview } from '../api/jobs'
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
 * Approves the CV and refetches the job, which resumes its polling. For a succeeded job it rebuilds the PDF: the
 * earlier PDF and review are dropped from the cache, so the new ones are fetched when they show.
 */
export function useApproveJob(jobId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (cv: unknown) => approveJob(jobId, cv),
    onSuccess: () => {
      client.removeQueries({ queryKey: ['pdf', jobId] })
      client.removeQueries({ queryKey: ['review', jobId] })
      return client.invalidateQueries({ queryKey: ['job', jobId] })
    },
  })
}
