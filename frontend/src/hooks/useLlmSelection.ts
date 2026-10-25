import { useCallback } from 'react'
import type { ModelDto, ProviderDto } from '../api/types'
import { useLocalStorage } from './useLocalStorage'
import { useProviderModels } from './useProviders'

export interface LlmSelection {
  providerId: string | null
  /** `null` for a provider without agents. */
  agentId: string | null
  modelId: string | null
  /** The choice can start a job: an agent's model, or a model of the provider's catalog. */
  complete: boolean
}

interface Saved {
  providerId: string | null
  agentId: string | null
  modelId: string | null
}

/**
 * Saved ids if they exist in the catalog, otherwise the first provider / agent / model. For a provider without agents
 * the saved model is the text typed by the user: it is kept as is and is complete once the catalog has it (or the
 * catalog is unavailable — the server checks it then); without a saved model the provider's default is used.
 */
export function resolveSelection(providers: ProviderDto[], models: ModelDto[] | undefined, saved: Saved): LlmSelection {
  const provider = providers.find(p => p.id === saved.providerId) ?? providers[0]
  if (!provider) return { providerId: null, agentId: null, modelId: null, complete: false }

  if (provider.agents) {
    const agent = provider.agents.find(a => a.id === saved.agentId) ?? provider.agents[0]
    const modelId = agent?.models.find(m => m === saved.modelId) ?? agent?.models[0] ?? null
    return { providerId: provider.id, agentId: agent?.id ?? null, modelId, complete: modelId !== null }
  }

  const modelId = saved.modelId ?? provider.defaultModelId ?? models?.[0]?.id ?? null
  const known = !models || models.some(m => m.id === modelId)
  return { providerId: provider.id, agentId: null, modelId, complete: !!modelId && known }
}

/**
 * Provider → agent → model choice persisted in `localStorage` (`cvacc.provider`, `cvacc.agent`, `cvacc.model`) and
 * resolved against the catalog. Switching to a provider without agents keeps the remembered agent for switching back;
 * a new provider or agent starts from its default model.
 */
export function useLlmSelection(providers: ProviderDto[] | undefined) {
  const [savedProvider, setSavedProvider] = useLocalStorage('cvacc.provider')
  const [savedAgent, setSavedAgent] = useLocalStorage('cvacc.agent')
  const [savedModel, setSavedModel] = useLocalStorage('cvacc.model')

  const provider = providers?.find(p => p.id === savedProvider) ?? providers?.[0]
  const models = useProviderModels(provider)
  const selection = resolveSelection(providers ?? [], models.data, {
    providerId: savedProvider,
    agentId: savedAgent,
    modelId: savedModel,
  })

  const selectProvider = useCallback(
    (providerId: string) => {
      setSavedProvider(providerId)
      setSavedModel(null)
    },
    [setSavedProvider, setSavedModel],
  )
  const selectAgent = useCallback(
    (agentId: string) => {
      setSavedAgent(agentId)
      setSavedModel(null)
    },
    [setSavedAgent, setSavedModel],
  )

  return { ...selection, provider, models, selectProvider, selectAgent, selectModel: setSavedModel }
}

export type LlmSelectionState = ReturnType<typeof useLlmSelection>
