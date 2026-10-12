import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { PipelineTabs, type PipelineTab } from './PipelineTabs'

const tabs: PipelineTab[] = [
  { id: 'input', label: 'Исходные данные', status: 'Succeeded', statusLabel: 'Заполнено' },
  { id: 'adapt', label: 'Адаптация под вакансию', status: 'Succeeded', hint: '0,5 с' },
  { id: 'render-latex', label: 'Генерация LaTeX', status: 'Running' },
  { id: 'export-pdf', label: 'Сборка PDF (1 страница A4)', status: 'Pending' },
]

function Harness() {
  const [selected, setSelected] = useState('adapt')
  return <PipelineTabs tabs={tabs} selected={selected} onSelect={setSelected} />
}

describe('PipelineTabs', () => {
  it('shows one vertical tab per step with its status and hint', () => {
    render(<Harness />)

    expect(screen.getByRole('tablist')).toHaveAttribute('aria-orientation', 'vertical')
    const items = screen.getAllByRole('tab')
    expect(items).toHaveLength(4)
    expect(within(items[0]).getByRole('img', { name: 'Заполнено' })).toBeInTheDocument()
    expect(items[1]).toHaveTextContent('Шаг 2Адаптация под вакансию0,5 с')
    expect(items[1]).toHaveAttribute('aria-selected', 'true')
    expect(items[1]).toHaveAttribute('tabindex', '0')
    expect(items[2]).toHaveAttribute('tabindex', '-1')
    expect(within(items[2]).getByRole('img', { name: 'Выполняется' })).toBeInTheDocument()
    expect(within(items[3]).getByRole('img', { name: 'Ожидание' })).toBeInTheDocument()
  })

  it('selects on click and moves with the arrow keys, Home and End', async () => {
    render(<Harness />)
    const selected = () => screen.getByRole('tab', { selected: true })

    await userEvent.click(screen.getByRole('tab', { name: /Генерация LaTeX/ }))
    expect(selected()).toHaveTextContent('Генерация LaTeX')

    await userEvent.keyboard('{ArrowDown}')
    expect(selected()).toHaveTextContent('Сборка PDF')
    expect(selected()).toHaveFocus()
    await userEvent.keyboard('{ArrowDown}')
    expect(selected()).toHaveTextContent('Исходные данные')
    await userEvent.keyboard('{ArrowUp}')
    expect(selected()).toHaveTextContent('Сборка PDF')
    await userEvent.keyboard('{Home}')
    expect(selected()).toHaveTextContent('Исходные данные')
    await userEvent.keyboard('{End}')
    expect(selected()).toHaveTextContent('Сборка PDF')
  })
})
