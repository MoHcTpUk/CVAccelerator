import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { makeJob } from '../test/utils'
import { JobProgress } from './JobProgress'

describe('JobProgress', () => {
  it('shows step labels, statuses, messages and durations', () => {
    const job = makeJob({
      status: 'Running',
      startedAt: '2026-10-12T10:00:01Z',
      currentStep: 'export-pdf',
      steps: [
        { name: 'copy-base-cv', status: 'Succeeded', startedAt: '2026-10-12T10:00:01Z', finishedAt: '2026-10-12T10:00:01.5Z', message: null },
        { name: 'render-latex', status: 'Succeeded', startedAt: '2026-10-12T10:00:01.5Z', finishedAt: '2026-10-12T10:00:02Z', message: null },
        { name: 'export-pdf', status: 'Running', startedAt: '2026-10-12T10:00:02Z', finishedAt: null, message: 'Подгонка под одну страницу: попытка 2 — 1 стр.' },
        { name: 'ats-score', status: 'Pending', startedAt: null, finishedAt: null, message: null },
      ],
    })

    render(<JobProgress job={job} />)

    const items = screen.getAllByRole('listitem')
    expect(items).toHaveLength(4)
    expect(items[0]).toHaveTextContent('Базовое CV без адаптации')
    expect(within(items[0]).getByRole('img', { name: 'Готово' })).toBeInTheDocument()
    expect(items[0]).toHaveTextContent('0,5 с')
    expect(items[1]).toHaveTextContent('Генерация LaTeX')
    expect(items[2]).toHaveTextContent('Сборка PDF (1 страница A4)')
    expect(within(items[2]).getByRole('img', { name: 'Выполняется' })).toBeInTheDocument()
    expect(items[2]).toHaveTextContent('Подгонка под одну страницу: попытка 2 — 1 стр.')
    expect(items[3]).toHaveTextContent('ats-score')
    expect(within(items[3]).getByRole('img', { name: 'Ожидание' })).toBeInTheDocument()
    expect(screen.getByText('Выполняется', { selector: '.badge' })).toBeInTheDocument()
  })

  it('shows the adapt label, the failed status and the total time', () => {
    const job = makeJob({
      status: 'Failed',
      startedAt: '2026-10-12T10:00:00Z',
      finishedAt: '2026-10-12T10:01:58Z',
      steps: [{ name: 'adapt', status: 'Failed', startedAt: '2026-10-12T10:00:00Z', finishedAt: '2026-10-12T10:01:58Z', message: 'Агент работает: 1 мин' }],
    })

    render(<JobProgress job={job} />)

    const item = screen.getByRole('listitem')
    expect(item).toHaveTextContent('Адаптация под вакансию')
    expect(item).toHaveTextContent('Агент работает: 1 мин')
    expect(within(item).getByRole('img', { name: 'Ошибка' })).toBeInTheDocument()
    expect(screen.getByText(/Общее время: 1 мин 58 с/)).toBeInTheDocument()
  })
})
