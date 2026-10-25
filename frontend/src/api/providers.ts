import { getJson } from './client'
import type { ModelDto, ProviderDto } from './types'

export function getProviders(signal?: AbortSignal): Promise<ProviderDto[]> {
  return getJson<ProviderDto[]>('/api/providers', signal)
}

/** The model catalog of a provider without agents (OpenRouter); 502 when the provider's catalog is unavailable. */
export function getProviderModels(providerId: string, signal?: AbortSignal): Promise<ModelDto[]> {
  return getJson<ModelDto[]>(`/api/providers/${encodeURIComponent(providerId)}/models`, signal)
}
