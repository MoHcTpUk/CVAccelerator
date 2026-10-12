import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { approveJob, getReview } from '../api/jobs'
import type { JobDto } from '../api/types'

/** Base and proposed CV of a job awaiting review; they do not change, so they are fetched once. */
export function useReview(job: JobDto) {
  const reviewUrl = job.status === 'AwaitingReview' ? job.reviewUrl : null
  return useQuery({
    queryKey: ['review', job.id],
    queryFn: ({ signal }) => getReview(reviewUrl!, signal),
    enabled: reviewUrl !== null,
    staleTime: Infinity,
  })
}

/** Approves the CV and refetches the job, which resumes its polling. */
export function useApproveJob(jobId: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (cv: unknown) => approveJob(jobId, cv),
    onSuccess: () => client.invalidateQueries({ queryKey: ['job', jobId] }),
  })
}
