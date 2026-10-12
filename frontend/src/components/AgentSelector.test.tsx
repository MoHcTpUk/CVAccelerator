import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { AgentDto } from '../api/types'
import { useAgentSelection } from '../hooks/useAgentSelection'
import { agents } from '../test/utils'
import { AgentSelector } from './AgentSelector'

function Harness({ catalog }: { catalog: AgentDto[] }) {
  const selection = useAgentSelection(catalog)
  return (
    <AgentSelector
      agents={catalog}
      agentId={selection.agentId}
      modelId={selection.modelId}
      onChange={selection.select}
    />
  )
}

const agentSelect = () => screen.getByLabelText('Агент') as HTMLSelectElement
const modelSelect = () => screen.getByLabelText('Модель') as HTMLSelectElement
const options = (select: HTMLSelectElement) => Array.from(select.options).map(o => o.value)

describe('AgentSelector', () => {
  it('defaults to the first agent and model', () => {
    render(<Harness catalog={agents} />)

    expect(agentSelect().value).toBe('claude')
    expect(modelSelect().value).toBe('claude-haiku-4-5')
    expect(options(modelSelect())).toEqual(['claude-haiku-4-5', 'claude-sonnet-5-5'])
  })

  it('model list follows the selected agent and the choice is saved', async () => {
    render(<Harness catalog={agents} />)

    await userEvent.selectOptions(agentSelect(), 'other')
    expect(options(modelSelect())).toEqual(['other-small', 'other-large'])
    expect(modelSelect().value).toBe('other-small')

    await userEvent.selectOptions(modelSelect(), 'other-large')
    expect(localStorage.getItem('cvacc.agent')).toBe('other')
    expect(localStorage.getItem('cvacc.model')).toBe('other-large')
  })

  it('restores the saved choice from localStorage', () => {
    localStorage.setItem('cvacc.agent', 'other')
    localStorage.setItem('cvacc.model', 'other-large')

    render(<Harness catalog={agents} />)

    expect(agentSelect().value).toBe('other')
    expect(modelSelect().value).toBe('other-large')
  })

  it('falls back to the first option when the saved value is not in the catalog', () => {
    localStorage.setItem('cvacc.agent', 'removed-agent')
    localStorage.setItem('cvacc.model', 'removed-model')

    render(<Harness catalog={agents} />)

    expect(agentSelect().value).toBe('claude')
    expect(modelSelect().value).toBe('claude-haiku-4-5')
  })

  it('falls back to the first model when only the saved model is unknown', () => {
    localStorage.setItem('cvacc.agent', 'other')
    localStorage.setItem('cvacc.model', 'removed-model')

    render(<Harness catalog={agents} />)

    expect(agentSelect().value).toBe('other')
    expect(modelSelect().value).toBe('other-small')
  })
})
