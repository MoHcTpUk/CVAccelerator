import { useQuery } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { getJob } from '../api/jobs'

const POLL_INTERVAL_MS = 1000

export function isNotFound(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404
}

/**
 * Polls the job every second until it is Succeeded, Failed, Cancelled, AwaitingSkills or AwaitingReview (a confirmation
 * refetches it); `onNotFound` runs when the job is gone (404).
 */
export function useJob(jobId: string | null, onNotFound?: () => void) {
  return useQuery({
    queryKey: ['job', jobId],
    queryFn: async ({ signal }) => {
      try {
        return await getJob(jobId!, signal)
      } catch (error) {
        if (isNotFound(error)) onNotFound?.()
        throw error
      }
    },
    enabled: jobId !== null,
    refetchInterval: q =>
      (q.state.data && ['Succeeded', 'Failed', 'Cancelled', 'AwaitingSkills', 'AwaitingReview'].includes(q.state.data.status)) || isNotFound(q.state.error)
        ? false
        : POLL_INTERVAL_MS,
    // 404 means the job expired (or never existed): retrying will not help.
    retry: (failureCount, error) => !isNotFound(error) && failureCount < 2,
  })
}

/** The job as `useJob` elsewhere last fetched it (e.g. for a tab's status); does not fetch by itself. */
export function useCachedJob(jobId: string | null) {
  return useQuery({
    queryKey: ['job', jobId],
    queryFn: ({ signal }) => getJob(jobId!, signal),
    enabled: false,
  }).data
}
