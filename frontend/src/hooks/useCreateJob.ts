import { useMutation } from '@tanstack/react-query'
import { createJob } from '../api/jobs'

export function useCreateJob() {
  return useMutation({ mutationFn: createJob })
}
