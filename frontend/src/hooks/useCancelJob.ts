import { useMutation, useQueryClient } from '@tanstack/react-query'
import { cancelJob } from '../api/jobs'

/** Cancels a job and refetches it, which resumes its polling until it is Cancelled. */
export function useCancelJob() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (jobId: string) => cancelJob(jobId),
    onSuccess: (_, jobId) => client.invalidateQueries({ queryKey: ['job', jobId] }),
  })
}
