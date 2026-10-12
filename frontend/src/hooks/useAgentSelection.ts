import { useCallback } from 'react'
import type { AgentDto } from '../api/types'
import { useLocalStorage } from './useLocalStorage'

export interface AgentSelection {
  agentId: string | null
  modelId: string | null
}

/** Saved ids if they exist in the catalog, otherwise the first agent / first model. */
export function resolveSelection(agents: AgentDto[], agentId: string | null, modelId: string | null): AgentSelection {
  const agent = agents.find(a => a.id === agentId) ?? agents[0]
  if (!agent) return { agentId: null, modelId: null }
  const model = agent.models.find(m => m === modelId) ?? agent.models[0] ?? null
  return { agentId: agent.id, modelId: model }
}

/** Agent/model choice persisted in `localStorage` (`cvacc.agent`, `cvacc.model`), resolved against the catalog. */
export function useAgentSelection(agents: AgentDto[] | undefined) {
  const [savedAgent, setSavedAgent] = useLocalStorage('cvacc.agent')
  const [savedModel, setSavedModel] = useLocalStorage('cvacc.model')
  const selection = resolveSelection(agents ?? [], savedAgent, savedModel)

  const select = useCallback(
    (agentId: string, modelId: string | null) => {
      setSavedAgent(agentId)
      setSavedModel(modelId)
    },
    [setSavedAgent, setSavedModel],
  )

  return { ...selection, select }
}
