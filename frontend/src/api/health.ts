import { send } from './client'
import type { HealthDto } from './types'

/** `GET /health` answers 503 with the same body when something is Unhealthy. */
export async function getHealth(signal?: AbortSignal): Promise<HealthDto> {
  const response = await send('/health', { headers: { Accept: 'application/json' }, signal }, [503])
  return (await response.json()) as HealthDto
}
