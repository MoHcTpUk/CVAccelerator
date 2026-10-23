import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { PromptDto } from '../api/types'
import { callsTo, jsonResponse, mockFetch, problemResponse, renderWithClient } from '../test/utils'
import { PromptsEditor } from './PromptsEditor'

const defaultText = '# Task\nRead {{VACANCY_FILE}}, write {{OUTPUT_FILE}}.\n'

const standard: PromptDto = {
  id: 'adapt-cv',
  title: 'Адаптация CV под вакансию',
  description: 'Инструкции агенту.',
  text: defaultText,
  defaultText,
  isCustomized: false,
  version: 'adapt-cv v4',
  placeholders: [
    { name: '{{VACANCY_FILE}}', value: 'vacancy.txt', description: 'файл с текстом вакансии' },
    { name: '{{OUTPUT_FILE}}', value: 'adapted-cv.json', description: 'файл, в который агент пишет адаптированное CV' },
  ],
}

const custom = (text: string): PromptDto => ({ ...standard, text, isCustomized: true, version: 'adapt-cv custom-1a2b3c4d' })

/** Serves the prompt list; PUT and POST /reset answer as the server does. */
function servePrompts(initial: PromptDto) {
  let current = initial
  return mockFetch((method, url, init) => {
    if (method === 'GET' && url === '/api/prompts') return jsonResponse([current])
    if (method === 'PUT' && url === '/api/prompts/adapt-cv') {
      const { text } = JSON.parse(init!.body as string) as { text: string }
      current = text === defaultText ? standard : custom(text)
      return jsonResponse(current)
    }
    if (method === 'POST' && url === '/api/prompts/adapt-cv/reset') {
      current = standard
      return jsonResponse(current)
    }
    throw new Error(`Unexpected request ${method} ${url}`)
  })
}

const textArea = () => screen.getByLabelText('Текст промпта')
const button = (name: string) => screen.getByRole('button', { name })

async function replaceText(text: string) {
  await userEvent.clear(textArea())
  await userEvent.click(textArea())
  await userEvent.paste(text)
}

describe('PromptsEditor', () => {
  it('shows the default prompt with its placeholders; nothing to save or reset', async () => {
    servePrompts(standard)
    renderWithClient(<PromptsEditor />)

    expect(await screen.findByRole('heading', { name: 'Адаптация CV под вакансию' })).toBeInTheDocument()
    expect(textArea()).toHaveValue(defaultText)
    expect(screen.getByText('По умолчанию')).toBeInTheDocument()
    expect(screen.getByText('adapt-cv v4')).toBeInTheDocument()
    expect(screen.getByText('{{OUTPUT_FILE}}').closest('li')).toHaveTextContent(
      '{{OUTPUT_FILE}} → adapted-cv.json — файл, в который агент пишет адаптированное CV',
    )
    expect(screen.queryByText(/нет в тексте/)).not.toBeInTheDocument()
    expect(button('Сохранить')).toBeDisabled()
    expect(button('Отменить изменения')).toBeDisabled()
    expect(button('Сбросить по умолчанию')).toBeDisabled()
  })

  it('saves an edited text and marks the prompt as changed', async () => {
    const fetchMock = servePrompts(standard)
    renderWithClient(<PromptsEditor />)
    await screen.findByText('По умолчанию')

    await replaceText('Only {{VACANCY_FILE}}')
    expect(screen.getByText(/есть несохранённые изменения/)).toBeInTheDocument()
    // A placeholder left out of the text is pointed out.
    expect(screen.getByText('{{OUTPUT_FILE}}').closest('li')).toHaveTextContent('нет в тексте')
    await userEvent.click(button('Сохранить'))

    expect(await screen.findByText('Изменён')).toBeInTheDocument()
    const [, put] = callsTo(fetchMock, 'PUT', '/api/prompts/adapt-cv')[0]
    expect(JSON.parse(put!.body as string)).toEqual({ text: 'Only {{VACANCY_FILE}}' })
    expect(textArea()).toHaveValue('Only {{VACANCY_FILE}}')
    expect(screen.getByText(/сохранено/)).toBeInTheDocument()
    expect(button('Сохранить')).toBeDisabled()
    expect(button('Сбросить по умолчанию')).toBeEnabled()
  })

  it('undoes unsaved edits', async () => {
    servePrompts(custom('Saved text'))
    renderWithClient(<PromptsEditor />)
    await screen.findByText('Изменён')

    await replaceText('Draft')
    await userEvent.click(button('Отменить изменения'))

    expect(textArea()).toHaveValue('Saved text')
    expect(button('Отменить изменения')).toBeDisabled()
  })

  it('resets a changed prompt to the default after confirmation', async () => {
    const fetchMock = servePrompts(custom('Saved text'))
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValueOnce(true)
    renderWithClient(<PromptsEditor />)
    await screen.findByText('Изменён')

    await userEvent.click(button('Сбросить по умолчанию'))
    expect(callsTo(fetchMock, 'POST', '/api/prompts/adapt-cv/reset')).toHaveLength(0)
    expect(textArea()).toHaveValue('Saved text')

    await userEvent.click(button('Сбросить по умолчанию'))
    expect(await screen.findByText('По умолчанию')).toBeInTheDocument()
    expect(confirm).toHaveBeenCalledTimes(2)
    expect(callsTo(fetchMock, 'POST', '/api/prompts/adapt-cv/reset')).toHaveLength(1)
    expect(textArea()).toHaveValue(defaultText)
    expect(button('Сбросить по умолчанию')).toBeDisabled()
  })

  it('resets unsaved edits of a default prompt without asking the server', async () => {
    const fetchMock = servePrompts(standard)
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    renderWithClient(<PromptsEditor />)
    await screen.findByText('По умолчанию')

    await replaceText('Draft')
    await userEvent.click(button('Сбросить по умолчанию'))

    expect(textArea()).toHaveValue(defaultText)
    expect(callsTo(fetchMock, 'POST', '/api/prompts/adapt-cv/reset')).toHaveLength(0)
  })

  it('does not save an empty prompt', async () => {
    servePrompts(standard)
    renderWithClient(<PromptsEditor />)
    await screen.findByText('По умолчанию')

    await userEvent.clear(textArea())

    expect(screen.getByRole('alert')).toHaveTextContent('Промпт не может быть пустым')
    expect(textArea()).toHaveAttribute('aria-invalid', 'true')
    expect(button('Сохранить')).toBeDisabled()
  })

  it('shows a rejected save and keeps the draft', async () => {
    mockFetch((method, url) => {
      if (method === 'GET' && url === '/api/prompts') return jsonResponse([standard])
      if (method === 'PUT' && url === '/api/prompts/adapt-cv') {
        return problemResponse(400, 'Bad Request', 'text: не длиннее 100000 символов')
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<PromptsEditor />)
    await screen.findByText('По умолчанию')

    await replaceText('Too long')
    await userEvent.click(button('Сохранить'))

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('text: не длиннее 100000 символов'))
    expect(textArea()).toHaveValue('Too long')
    expect(screen.getByText('По умолчанию')).toBeInTheDocument()
  })
})
