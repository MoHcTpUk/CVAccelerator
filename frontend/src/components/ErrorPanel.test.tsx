import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { ErrorPanel } from './ErrorPanel'

describe('ErrorPanel', () => {
  it('renders nothing without an error', () => {
    const { container } = render(<ErrorPanel />)
    expect(container).toBeEmptyDOMElement()
  })

  it('shows the step and message, with details collapsed by default', async () => {
    render(
      <ErrorPanel
        jobError={{ step: 'export-pdf', message: 'Ошибка компиляции LaTeX: Undefined control sequence (строка 12)', details: 'cv.log:\n! Undefined control sequence.' }}
      />,
    )

    expect(screen.getByRole('heading')).toHaveTextContent('Сборка PDF (1 страница A4)')
    expect(screen.getByText(/Ошибка компиляции LaTeX/)).toBeInTheDocument()
    const details = screen.getByText('Подробности').closest('details')!
    expect(details).not.toHaveAttribute('open')
    expect(details.querySelector('pre')).toHaveTextContent('! Undefined control sequence.')

    await userEvent.click(screen.getByText('Подробности'))
    expect(details).toHaveAttribute('open')
  })

  it('shows ProblemDetails title and detail of an API error', () => {
    const error = new ApiError(400, { title: 'Bad Request', status: 400, detail: 'Текст вакансии пуст' })
    render(<ErrorPanel apiError={error} />)

    expect(screen.getByRole('heading')).toHaveTextContent('Bad Request')
    expect(screen.getByText('Текст вакансии пуст')).toBeInTheDocument()
  })
})
