import { useQuery } from '@tanstack/react-query'
import { getProviderModels, getProviders } from '../api/providers'
import type { ProviderDto } from '../api/types'

/** The server caches the catalog for an hour too. */
const MODELS_STALE_MS = 60 * 60_000

export function useProviders() {
  return useQuery({
    queryKey: ['providers'],
    queryFn: ({ signal }) => getProviders(signal),
    staleTime: Infinity,
  })
}

/** Model catalog of a provider without agents; nothing is loaded for one with agents. */
export function useProviderModels(provider: ProviderDto | undefined) {
  const providerId = provider && provider.agents === null ? provider.id : null
  return useQuery({
    queryKey: ['providers', providerId, 'models'],
    queryFn: ({ signal }) => (providerId ? getProviderModels(providerId, signal) : Promise.resolve([])),
    enabled: providerId !== null,
    staleTime: MODELS_STALE_MS,
    retry: false,
  })
}
