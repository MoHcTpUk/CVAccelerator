import type { AgentDto } from '../api/types'

interface Props {
  agents: AgentDto[]
  agentId: string | null
  modelId: string | null
  onChange: (agentId: string, modelId: string | null) => void
  disabled?: boolean
}

export function AgentSelector({ agents, agentId, modelId, onChange, disabled }: Props) {
  const models = agents.find(a => a.id === agentId)?.models ?? []

  return (
    <div className="field-row">
      <div className="field">
        <label htmlFor="agent-select">Агент</label>
        <select
          id="agent-select"
          value={agentId ?? ''}
          disabled={disabled || agents.length === 0}
          onChange={e => {
            const agent = agents.find(a => a.id === e.target.value)
            onChange(e.target.value, agent?.models[0] ?? null)
          }}
        >
          {agents.map(a => (
            <option key={a.id} value={a.id}>
              {a.displayName}
            </option>
          ))}
        </select>
      </div>
      <div className="field">
        <label htmlFor="model-select">Модель</label>
        <select
          id="model-select"
          value={modelId ?? ''}
          disabled={disabled || models.length === 0}
          onChange={e => agentId && onChange(agentId, e.target.value)}
        >
          {models.map(m => (
            <option key={m} value={m}>
              {m}
            </option>
          ))}
        </select>
      </div>
    </div>
  )
}
