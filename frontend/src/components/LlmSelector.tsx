import { useId } from 'react'
import type { ProviderDto } from '../api/types'
import type { LlmSelectionState } from '../hooks/useLlmSelection'
import { formatModelInfo } from '../lib/format'

interface Props {
  providers: ProviderDto[]
  llm: LlmSelectionState
  disabled?: boolean
}

/**
 * Провайдер → агент → модель. A provider with agents (Orca) offers its agents and their models as selects; one without
 * agents (OpenRouter) offers its whole model catalog as a searchable input.
 */
export function LlmSelector({ providers, llm, disabled }: Props) {
  const { provider } = llm
  const agents = provider?.agents ?? null
  const models = agents?.find(a => a.id === llm.agentId)?.models ?? []
  const id = useId()

  return (
    <div className="field-row">
      <div className="field">
        <label htmlFor={`${id}provider`}>Провайдер</label>
        <select
          id={`${id}provider`}
          value={llm.providerId ?? ''}
          disabled={disabled || providers.length === 0}
          onChange={e => llm.selectProvider(e.target.value)}
        >
          {providers.map(p => (
            <option key={p.id} value={p.id}>
              {p.displayName}
            </option>
          ))}
        </select>
      </div>
      {agents ? (
        <>
          <div className="field">
            <label htmlFor={`${id}agent`}>Агент</label>
            <select
              id={`${id}agent`}
              value={llm.agentId ?? ''}
              disabled={disabled || agents.length === 0}
              onChange={e => llm.selectAgent(e.target.value)}
            >
              {agents.map(a => (
                <option key={a.id} value={a.id}>
                  {a.displayName}
                </option>
              ))}
            </select>
          </div>
          <div className="field">
            <label htmlFor={`${id}model`}>Модель</label>
            <select
              id={`${id}model`}
              value={llm.modelId ?? ''}
              disabled={disabled || models.length === 0}
              onChange={e => llm.selectModel(e.target.value)}
            >
              {models.map(m => (
                <option key={m} value={m}>
                  {m}
                </option>
              ))}
            </select>
          </div>
        </>
      ) : (
        provider && <CatalogModelInput providerName={provider.displayName} llm={llm} disabled={disabled} />
      )}
    </div>
  )
}

/** Model of a provider without agents: free text with suggestions from the provider's catalog. */
function CatalogModelInput({
  providerName,
  llm,
  disabled,
}: {
  providerName: string
  llm: LlmSelectionState
  disabled?: boolean
}) {
  const catalog = llm.models.data
  const model = catalog?.find(m => m.id === llm.modelId)
  const id = useId()

  let note = null
  if (llm.models.isPending) note = <span className="hint">Загрузка каталога моделей…</span>
  else if (llm.models.error)
    note = <span className="field-error">Каталог моделей недоступен: {llm.models.error.message}</span>
  else if (!llm.modelId) note = <span className="field-error">Выберите модель</span>
  else if (!model) note = <span className="field-error">Модели нет в каталоге {providerName}</span>
  else if (formatModelInfo(model)) note = <span className="hint">{formatModelInfo(model)}</span>

  return (
    <div className="field model-field">
      <label htmlFor={`${id}model`}>Модель</label>
      <input
        id={`${id}model`}
        type="text"
        list={`${id}options`}
        value={llm.modelId ?? ''}
        disabled={disabled}
        placeholder="Поиск: anthropic/, openai/, gemini…"
        spellCheck={false}
        autoComplete="off"
        onChange={e => llm.selectModel(e.target.value.trim())}
      />
      <datalist id={`${id}options`}>
        {catalog?.map(m => (
          <option key={m.id} value={m.id} label={[m.name, formatModelInfo(m)].filter(Boolean).join(' · ')} />
        ))}
      </datalist>
      {note}
    </div>
  )
}
