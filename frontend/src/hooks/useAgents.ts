import { useQuery } from '@tanstack/react-query'
import { getAgents } from '../api/agents'

export function useAgents() {
  return useQuery({
    queryKey: ['agents'],
    queryFn: ({ signal }) => getAgents(signal),
    staleTime: Infinity,
  })
}
