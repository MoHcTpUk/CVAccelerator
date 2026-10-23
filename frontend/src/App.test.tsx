import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'
import type { JobDto } from './api/types'
import { agents, callsTo, jsonResponse, makeApplication, makeJob, mockFetch, problemResponse, renderWithClient, validCvText } from './test/utils'

const healthy = { status: 'Healthy', checks: [{ name: 'orca', status: 'Healthy', description: 'Orca 1.4.221', durationMs: 5 }] }

const artifact = (step: string, extension: string) => ({
  artifactUrl: `/api/jobs/job1/steps/${step}/artifact`,
  artifactFileName: `cv-northwind-health-2026-10-12.${extension}`,
  summary: null,
})

const running = makeJob({
  status: 'Running',
  startedAt: '2026-10-12T10:00:01Z',
  currentStep: 'adapt',
  steps: [
    { name: 'adapt', status: 'Running', startedAt: '2026-10-12T10:00:01Z', finishedAt: null, message: 'Агент запущен', artifactUrl: null, artifactFileName: null, summary: null },
    { name: 'render-latex', status: 'Pending', startedAt: null, finishedAt: null, message: null, artifactUrl: null, artifactFileName: null, summary: null },
    { name: 'export-pdf', status: 'Pending', startedAt: null, finishedAt: null, message: null, artifactUrl: null, artifactFileName: null, summary: null },
  ],
})

const succeeded = makeJob({
  status: 'Succeeded',
  startedAt: '2026-10-12T10:00:01Z',
  finishedAt: '2026-10-12T10:02:00Z',
  steps: [
    { name: 'adapt', status: 'Succeeded', startedAt: '2026-10-12T10:00:01Z', finishedAt: '2026-10-12T10:01:58Z', message: 'Агент работает: 1 мин', ...artifact('adapt', 'json'), summary: '1. **Summary rewritten** — .NET focus\n2. **Skills reorganized** — Docker first' },
    { name: 'render-latex', status: 'Succeeded', startedAt: '2026-10-12T10:01:58Z', finishedAt: '2026-10-12T10:01:58.1Z', message: null, ...artifact('render-latex', 'tex') },
    { name: 'export-pdf', status: 'Succeeded', startedAt: '2026-10-12T10:01:58.1Z', finishedAt: '2026-10-12T10:02:00Z', message: 'Готово: 1 стр.', ...artifact('export-pdf', 'pdf') },
  ],
  pdfUrl: '/api/jobs/job1/pdf',
  fileName: 'cv-northwind-health-2026-10-12.pdf',
})

/** Serves agents, health and an empty history; GET of the job walks through `sequence`, then repeats the last state. */
function serveBackend(sequence: JobDto[], post?: () => Response) {
  let polls = 0
  return mockFetch((method, url) => {
    if (url === '/health') return jsonResponse(healthy)
    if (url === '/api/agents') return jsonResponse(agents)
    if (method === 'GET' && url === '/api/applications') return jsonResponse([])
    if (method === 'POST' && url === '/api/jobs') return post ? post() : jsonResponse({ jobId: 'job1' }, 202)
    if (method === 'GET' && url === '/api/jobs/job1') return jsonResponse(sequence[Math.min(polls++, sequence.length - 1)])
    if (method === 'GET' && url === '/api/jobs/job1/pdf') {
      return new Response(new Blob(['%PDF-1.7'], { type: 'application/pdf' }), { headers: { 'content-type': 'application/pdf' } })
    }
    throw new Error(`Unexpected request ${method} ${url}`)
  })
}

async function fillForm() {
  await screen.findByRole('option', { name: 'Claude Code' })
  await userEvent.type(screen.getByLabelText('Текст вакансии'), 'Senior .NET Engineer at Northwind Health')
  await userEvent.click(screen.getByLabelText('Базовое CV (JSON Resume)'))
  await userEvent.paste(validCvText)
}

const adaptButton = () => screen.getByRole('button', { name: /Адаптировать|Сгенерировать/ })
const tab = (name: RegExp) => screen.getByRole('tab', { name })

describe('App', () => {
  const createObjectURL = vi.fn(() => 'blob:mock-pdf')
  const revokeObjectURL = vi.fn()

  beforeEach(() => {
    Object.defineProperty(URL, 'createObjectURL', { value: createObjectURL, configurable: true, writable: true })
    Object.defineProperty(URL, 'revokeObjectURL', { value: revokeObjectURL, configurable: true, writable: true })
  })

  afterEach(() => {
    createObjectURL.mockClear()
    revokeObjectURL.mockClear()
  })

  it('creates a job, polls it to success and previews / offers the PDF', async () => {
    const queued = makeJob()
    const fetchMock = serveBackend([queued, running, succeeded])
    renderWithClient(<App />)

    await fillForm()
    expect(adaptButton()).toBeEnabled()
    await userEvent.click(adaptButton())

    const [, init] = callsTo(fetchMock, 'POST', '/api/jobs')[0]
    expect(JSON.parse(init!.body as string)).toEqual({
      vacancyText: 'Senior .NET Engineer at Northwind Health',
      baseCv: JSON.parse(validCvText),
      agentId: 'claude',
      modelId: 'claude-haiku-4-5',
      review: true,
    })
    expect(sessionStorage.getItem('cvacc.jobId')).toBe('job1')

    // The selected tab follows the running step.
    expect(await screen.findByText('Агент запущен', {}, { timeout: 4000 })).toBeInTheDocument()
    expect(tab(/Адаптация под вакансию/)).toHaveAttribute('aria-selected', 'true')
    // The start controls live in the footer, outside the tabs.
    expect(adaptButton()).toBeDisabled()
    await userEvent.click(tab(/Исходные данные/))

    // Once the user left the current step, the tab stays where it is.
    await waitFor(() => expect(within(tab(/Сборка PDF/)).getByRole('img', { name: 'Готово' })).toBeInTheDocument(), { timeout: 5000 })
    expect(tab(/Исходные данные/)).toHaveAttribute('aria-selected', 'true')
    await userEvent.click(tab(/Сборка PDF/))
    const iframe = await screen.findByTitle('Предпросмотр PDF', {}, { timeout: 5000 })
    expect(iframe).toHaveAttribute('src', 'blob:mock-pdf')
    expect(createObjectURL).toHaveBeenCalledOnce()
    expect(callsTo(fetchMock, 'GET', '/api/jobs/job1/pdf')).toHaveLength(1)
    expect(callsTo(fetchMock, 'GET', '/api/jobs/job1').length).toBeGreaterThanOrEqual(3)

    // Every step offers its own result for download.
    const download = screen.getByRole('link', { name: 'Скачать PDF' })
    expect(download).toHaveAttribute('href', '/api/jobs/job1/steps/export-pdf/artifact')
    expect(download).toHaveAttribute('download', 'cv-northwind-health-2026-10-12.pdf')
    await userEvent.click(tab(/Генерация LaTeX/))
    expect(screen.getByRole('link', { name: 'Скачать LaTeX' })).toHaveAttribute(
      'href',
      '/api/jobs/job1/steps/render-latex/artifact',
    )
    await userEvent.click(tab(/Адаптация/))
    expect(screen.getByRole('link', { name: 'Скачать CV (JSON)' })).toHaveAttribute(
      'download',
      'cv-northwind-health-2026-10-12.json',
    )
    // The agent's report of what it changed.
    const summary = screen.getByRole('region', { name: 'Что сделано' })
    expect(within(summary).getAllByRole('listitem').map(li => li.textContent)).toEqual([
      'Summary rewritten — .NET focus',
      'Skills reorganized — Docker first',
    ])
    expect(within(summary).getByText('Summary rewritten').tagName).toBe('STRONG')
    // The same input would produce the same CV: the button waits for a change.
    expect(adaptButton()).toBeDisabled()

    // Polling stops once the job is finished.
    const polls = callsTo(fetchMock, 'GET', '/api/jobs/job1').length
    await new Promise(resolve => setTimeout(resolve, 1500))
    expect(callsTo(fetchMock, 'GET', '/api/jobs/job1')).toHaveLength(polls)

    await userEvent.click(tab(/Исходные данные/))
    await userEvent.type(screen.getByLabelText('Текст вакансии'), ' (remote)')
    expect(adaptButton()).toBeEnabled()
  })

  it('pauses for review, then sends the approved CV and continues to the PDF', async () => {
    const awaiting = makeJob({
      status: 'AwaitingReview',
      startedAt: '2026-10-12T10:00:01Z',
      currentStep: 'review',
      reviewUrl: '/api/jobs/job1/review',
      steps: [
        { name: 'adapt', status: 'Succeeded', startedAt: '2026-10-12T10:00:01Z', finishedAt: '2026-10-12T10:00:30Z', message: null, artifactUrl: null, artifactFileName: null, summary: null },
        { name: 'review', status: 'Running', startedAt: '2026-10-12T10:00:30Z', finishedAt: null, message: 'Ожидает проверки изменений', artifactUrl: null, artifactFileName: null, summary: null },
        { name: 'render-latex', status: 'Pending', startedAt: null, finishedAt: null, message: null, artifactUrl: null, artifactFileName: null, summary: null },
        { name: 'export-pdf', status: 'Pending', startedAt: null, finishedAt: null, message: null, artifactUrl: null, artifactFileName: null, summary: null },
      ],
    })
    let approved = false
    const fetchMock = mockFetch((method, url) => {
      if (url === '/health') return jsonResponse(healthy)
      if (url === '/api/agents') return jsonResponse(agents)
      if (method === 'POST' && url === '/api/jobs') return jsonResponse({ jobId: 'job1' }, 202)
      if (method === 'GET' && url === '/api/jobs/job1') return jsonResponse(approved ? succeeded : awaiting)
      if (method === 'GET' && url === '/api/jobs/job1/review') {
        return jsonResponse({ baseCv: validCvText, proposedCv: validCvText.replace('Test Person', 'Test Person, MSc') })
      }
      if (method === 'POST' && url === '/api/jobs/job1/approve') {
        approved = true
        return jsonResponse({ jobId: 'job1' }, 202)
      }
      if (method === 'GET' && url === '/api/jobs/job1/pdf') {
        return new Response(new Blob(['%PDF-1.7'], { type: 'application/pdf' }), { headers: { 'content-type': 'application/pdf' } })
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<App />)

    await fillForm()
    await userEvent.click(adaptButton())

    expect(await screen.findByText('Ожидает проверки', {}, { timeout: 4000 })).toBeInTheDocument()
    const approve = await screen.findByRole('button', { name: 'Подтвердить и собрать PDF' }, { timeout: 4000 })
    // Polling pauses while the job waits for the user.
    const polls = callsTo(fetchMock, 'GET', '/api/jobs/job1').length
    await new Promise(resolve => setTimeout(resolve, 1200))
    expect(callsTo(fetchMock, 'GET', '/api/jobs/job1')).toHaveLength(polls)

    await userEvent.click(approve)

    expect(await screen.findByTitle('Предпросмотр PDF', {}, { timeout: 5000 })).toHaveAttribute('src', 'blob:mock-pdf')
    const [, init] = callsTo(fetchMock, 'POST', '/api/jobs/job1/approve')[0]
    expect(JSON.parse(init!.body as string)).toEqual({ cv: { basics: { name: 'Test Person, MSc' }, work: [] } })
    expect(screen.queryByRole('region', { name: 'Проверка изменений' })).not.toBeInTheDocument()
  })

  it('sends review: false when the review checkbox is off and remembers it', async () => {
    const fetchMock = serveBackend([makeJob()])
    renderWithClient(<App />)

    await fillForm()
    await userEvent.click(screen.getByLabelText('Проверить изменения перед генерацией PDF'))
    await userEvent.click(adaptButton())

    await waitFor(() => expect(callsTo(fetchMock, 'POST', '/api/jobs')).toHaveLength(1))
    const [, init] = callsTo(fetchMock, 'POST', '/api/jobs')[0]
    expect(JSON.parse(init!.body as string)).toMatchObject({ review: false })
    expect(localStorage.getItem('cvacc.review')).toBe('false')
  })

  it('shows ProblemDetails of a rejected POST and re-enables the button', async () => {
    serveBackend([], () => problemResponse(400, 'Bad Request', 'Модель \'x\' недоступна для агента \'claude\''))
    renderWithClient(<App />)

    await fillForm()
    await userEvent.click(adaptButton())

    const panel = await screen.findByRole('alert', { name: 'Ошибка' })
    expect(panel).toHaveTextContent('Bad Request')
    expect(panel).toHaveTextContent('Модель \'x\' недоступна для агента \'claude\'')
    expect(adaptButton()).toBeEnabled()
    expect(sessionStorage.getItem('cvacc.jobId')).toBeNull()
  })

  it('shows the failed step and lets the user retry', async () => {
    const failed = makeJob({
      status: 'Failed',
      finishedAt: '2026-10-12T10:00:05Z',
      steps: [{ name: 'adapt', status: 'Failed', startedAt: '2026-10-12T10:00:01Z', finishedAt: '2026-10-12T10:00:05Z', message: null, artifactUrl: null, artifactFileName: null, summary: null }],
      error: { step: 'adapt', message: 'Orca не запущена', details: 'orca status: exit 1' },
    })
    serveBackend([running, failed])
    renderWithClient(<App />)

    await fillForm()
    await userEvent.click(adaptButton())

    const panel = await screen.findByRole('alert', { name: 'Ошибка' }, { timeout: 5000 })
    expect(panel).toHaveTextContent('Адаптация под вакансию')
    expect(panel).toHaveTextContent('Orca не запущена')
    expect(tab(/Адаптация под вакансию/)).toHaveAttribute('aria-selected', 'true')
    expect(adaptButton()).toBeEnabled()
  })

  it('cancels the running job', async () => {
    const cancelled = makeJob({
      status: 'Cancelled',
      finishedAt: '2026-10-12T10:00:05Z',
      steps: [
        { name: 'adapt', status: 'Failed', startedAt: '2026-10-12T10:00:01Z', finishedAt: '2026-10-12T10:00:05Z', message: 'Выполнение отменено', artifactUrl: null, artifactFileName: null, summary: null },
      ],
    })
    let cancelRequested = false
    const fetchMock = mockFetch((method, url) => {
      if (url === '/health') return jsonResponse(healthy)
      if (url === '/api/agents') return jsonResponse(agents)
      if (method === 'POST' && url === '/api/jobs') return jsonResponse({ jobId: 'job1' }, 202)
      if (method === 'GET' && url === '/api/jobs/job1') return jsonResponse(cancelRequested ? cancelled : running)
      if (method === 'POST' && url === '/api/jobs/job1/cancel') {
        cancelRequested = true
        return jsonResponse({ jobId: 'job1' }, 202)
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<App />)

    const cancelButton = () => screen.getByRole('button', { name: /Отмена/ })
    await fillForm()
    expect(cancelButton()).toBeDisabled()
    await userEvent.click(adaptButton())
    expect(await screen.findByText('Агент запущен', {}, { timeout: 4000 })).toBeInTheDocument()

    await userEvent.click(cancelButton())
    expect(callsTo(fetchMock, 'POST', '/api/jobs/job1/cancel')).toHaveLength(1)
    expect(await screen.findByText('Отменено', { selector: '.badge' }, { timeout: 4000 })).toBeInTheDocument()
    expect(cancelButton()).toBeDisabled()
    expect(adaptButton()).toBeEnabled()
  })

  it('resets the vacancy and the finished job but keeps the base CV', async () => {
    serveBackend([succeeded])
    renderWithClient(<App />)

    const resetButton = () => screen.getByRole('button', { name: 'Сброс' })
    await screen.findByRole('option', { name: 'Claude Code' })
    expect(resetButton()).toBeDisabled()
    await fillForm()
    await userEvent.type(screen.getByLabelText('Компания'), 'Northwind Health')
    await userEvent.type(screen.getByLabelText('Ссылка на вакансию'), 'https://northwind.example/jobs/42')
    expect(resetButton()).toBeEnabled()
    await userEvent.click(adaptButton())
    expect(await screen.findByText('Готово', { selector: '.pipeline-summary .badge' }, { timeout: 4000 })).toBeInTheDocument()

    await userEvent.click(resetButton())
    expect(tab(/Исходные данные/)).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByLabelText('Текст вакансии')).toHaveValue('')
    expect(screen.getByLabelText('Компания')).toHaveValue('')
    expect(screen.getByLabelText('Ссылка на вакансию')).toHaveValue('')
    expect(screen.getByLabelText('Базовое CV (JSON Resume)')).toHaveValue(validCvText)
    expect(screen.queryByText('Готово', { selector: '.pipeline-summary .badge' })).not.toBeInTheDocument()
    expect(sessionStorage.getItem('cvacc.jobId')).toBeNull()
    expect(resetButton()).toBeDisabled()
  })

  it('resumes polling of the job saved in sessionStorage after a reload', async () => {
    sessionStorage.setItem('cvacc.jobId', 'job1')
    const fetchMock = serveBackend([running, succeeded])
    renderWithClient(<App />)

    expect(await screen.findByText('Агент запущен', {}, { timeout: 4000 })).toBeInTheDocument()
    expect(await screen.findByTitle('Предпросмотр PDF', {}, { timeout: 5000 })).toHaveAttribute('src', 'blob:mock-pdf')
    expect(callsTo(fetchMock, 'GET', '/api/jobs/job1').length).toBeGreaterThanOrEqual(2)
    expect(callsTo(fetchMock, 'POST', '/api/jobs')).toHaveLength(0)
  })

  it('forgets a saved job that no longer exists', async () => {
    sessionStorage.setItem('cvacc.jobId', 'gone')
    const fetchMock = mockFetch((_, url) => {
      if (url === '/health') return jsonResponse(healthy)
      if (url === '/api/agents') return jsonResponse(agents)
      if (url === '/api/jobs/gone') return problemResponse(404, 'Not Found', 'Задача не найдена')
      throw new Error(`Unexpected request ${url}`)
    })
    renderWithClient(<App />)

    await waitFor(() => expect(sessionStorage.getItem('cvacc.jobId')).toBeNull())
    expect(await screen.findByText('Общее время: —')).toBeInTheDocument()
    expect(screen.queryByRole('alert', { name: 'Ошибка' })).not.toBeInTheDocument()
    await new Promise(resolve => setTimeout(resolve, 1200))
    expect(callsTo(fetchMock, 'GET', '/api/jobs/gone')).toHaveLength(1)
  })

  it('sends company and link, then records the ready CV with «Отправлено»', async () => {
    let job = makeJob({ ...succeeded, companyName: 'Northwind Health', vacancyUrl: 'https://northwind.example/jobs/42' })
    const history = [makeApplication(7, 'Northwind Health', null, { jobId: 'job1' }), makeApplication(3, 'Northwind Health Labs')]
    const fetchMock = mockFetch((method, url) => {
      if (url === '/health') return jsonResponse(healthy)
      if (url === '/api/agents') return jsonResponse(agents)
      if (method === 'POST' && url === '/api/jobs') return jsonResponse({ jobId: 'job1' }, 202)
      if (method === 'GET' && url === '/api/jobs/job1') return jsonResponse(job)
      if (method === 'GET' && url === '/api/jobs/job1/pdf') return new Response(new Blob(['%PDF-1.7']), { headers: { 'content-type': 'application/pdf' } })
      if (method === 'POST' && url === '/api/applications') {
        job = { ...job, applicationId: 7 }
        return jsonResponse({ id: 7 }, 201)
      }
      if (method === 'GET' && url === '/api/applications') return jsonResponse(job.applicationId ? history : [])
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<App />)

    await fillForm()
    await userEvent.type(screen.getByLabelText('Компания'), ' Northwind Health ')
    await userEvent.type(screen.getByLabelText('Ссылка на вакансию'), 'https://northwind.example/jobs/42')
    const sent = screen.getByRole('button', { name: 'Отправлено' })
    expect(sent).toBeDisabled()
    await userEvent.click(adaptButton())

    const [, init] = callsTo(fetchMock, 'POST', '/api/jobs')[0]
    expect(JSON.parse(init!.body as string)).toMatchObject({
      companyName: 'Northwind Health',
      vacancyUrl: 'https://northwind.example/jobs/42',
    })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Отправлено' })).toBeEnabled())
    await userEvent.click(screen.getByRole('button', { name: 'Отправлено' }))

    expect(await screen.findByRole('button', { name: 'Отправлено ✓' })).toBeDisabled()
    const [, post] = callsTo(fetchMock, 'POST', '/api/applications')[0]
    expect(JSON.parse(post!.body as string)).toEqual({ jobId: 'job1' })
    // Back on the input the history is reloaded; the application just recorded is not reported as sent before.
    await userEvent.click(tab(/Исходные данные/))
    expect(await screen.findByRole('status')).toHaveTextContent(/^Уже отправляли: «Northwind Health Labs» — /)
  })

  it('switches to the history and back', async () => {
    mockFetch((method, url) => {
      if (url === '/health') return jsonResponse(healthy)
      if (url === '/api/agents') return jsonResponse(agents)
      if (method === 'GET' && url === '/api/applications') return jsonResponse([])
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<App />)

    await userEvent.click(screen.getByRole('button', { name: 'История' }))
    expect(await screen.findByRole('heading', { name: 'История подач' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Адаптировать|Сгенерировать/ })).not.toBeInTheDocument()
    expect(localStorage.getItem('cvacc.view')).toBe('history')

    await userEvent.click(screen.getByRole('button', { name: 'Адаптация' }))
    expect(adaptButton()).toBeInTheDocument()
  })

  it('switches to the prompts and keeps an unsaved edit when switching away and back', async () => {
    const prompt = {
      id: 'adapt-cv', title: 'Адаптация CV под вакансию', description: 'Инструкции агенту.', text: 'Default',
      defaultText: 'Default', isCustomized: false, version: 'adapt-cv v4', placeholders: [],
    }
    mockFetch((method, url) => {
      if (url === '/health') return jsonResponse(healthy)
      if (url === '/api/agents') return jsonResponse(agents)
      if (method === 'GET' && url === '/api/prompts') return jsonResponse([prompt])
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<App />)

    await userEvent.click(screen.getByRole('button', { name: 'Промпты' }))
    expect(await screen.findByRole('heading', { name: 'Промпты для AI' })).toBeInTheDocument()
    expect(localStorage.getItem('cvacc.view')).toBe('prompts')
    expect(screen.queryByRole('button', { name: /Адаптировать|Сгенерировать/ })).not.toBeInTheDocument()
    await userEvent.type(await screen.findByLabelText('Текст промпта'), ' edited')

    await userEvent.click(screen.getByRole('button', { name: 'Адаптация' }))
    expect(adaptButton()).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Промпты для AI' })).not.toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Промпты' }))
    expect(screen.getByLabelText('Текст промпта')).toHaveValue('Default edited')
  })

  it('opens an application from the «Уже отправляли» notice in the history, highlighted', async () => {
    mockFetch((method, url) => {
      if (url === '/health') return jsonResponse(healthy)
      if (url === '/api/agents') return jsonResponse(agents)
      if (method === 'GET' && url === '/api/applications') return jsonResponse([makeApplication(5, 'Northwind Health')])
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<App />)

    await userEvent.type(screen.getByLabelText('Компания'), 'northwind')
    await userEvent.click(await screen.findByRole('button', { name: /^«Northwind Health» — / }))
    expect(await screen.findByRole('heading', { name: 'История подач' })).toBeInTheDocument()
    expect(screen.getByText('Northwind Health').closest('tr')).toHaveClass('history-highlight')

    // The «История» switch opens the history without a highlight.
    await userEvent.click(screen.getByRole('button', { name: 'Адаптация' }))
    await userEvent.click(screen.getByRole('button', { name: 'История' }))
    expect((await screen.findByText('Northwind Health')).closest('tr')).not.toHaveClass('history-highlight')
  })

  it('restores the last valid CV from localStorage', async () => {
    localStorage.setItem('cvacc.baseCv', validCvText)
    serveBackend([])
    renderWithClient(<App />)

    expect(screen.getByLabelText('Базовое CV (JSON Resume)')).toHaveValue(validCvText)
    expect(await screen.findByText('JSON корректен')).toBeInTheDocument()
  })

  it('shows unhealthy checks in a banner', async () => {
    mockFetch((_, url) => {
      if (url === '/health') {
        return jsonResponse({ status: 'Unhealthy', checks: [{ name: 'orca', status: 'Unhealthy', description: 'Orca не запущена', durationMs: 3 }] }, 503)
      }
      if (url === '/api/agents') return jsonResponse(agents)
      throw new Error(`Unexpected request ${url}`)
    })
    renderWithClient(<App />)

    expect(await screen.findByRole('status')).toHaveTextContent('orca: Orca не запущена')
  })
})
