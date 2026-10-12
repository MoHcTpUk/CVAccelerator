import { getJson } from './client'
import type { AgentDto } from './types'

export function getAgents(signal?: AbortSignal): Promise<AgentDto[]> {
  return getJson<AgentDto[]>('/api/agents', signal)
}
