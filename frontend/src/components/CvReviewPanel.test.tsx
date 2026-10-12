import { EditorView } from '@codemirror/view'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { callsTo, jsonResponse, makeJob, mockFetch, renderWithClient } from '../test/utils'
import CvReviewPanel from './CvReviewPanel'

const baseCv = JSON.stringify({ basics: { name: 'Test Person', label: 'Developer' } }, null, 2)
const proposedCv = JSON.stringify({ basics: { name: 'Test Person', label: 'Senior .NET Engineer' } }, null, 2)
const job = makeJob({ status: 'AwaitingReview', currentStep: 'review', reviewUrl: '/api/jobs/job1/review' })

function serve() {
  return mockFetch((method, url) => {
    if (method === 'GET' && url === '/api/jobs/job1/review') return jsonResponse({ baseCv, proposedCv })
    if (method === 'POST' && url === '/api/jobs/job1/approve') return jsonResponse({ jobId: 'job1' }, 202)
    if (method === 'GET' && url === '/api/jobs/job1') return jsonResponse(makeJob())
    throw new Error(`Unexpected request ${method} ${url}`)
  })
}

/** The editable CodeMirror view (the only one in unified mode). */
async function editor(): Promise<EditorView> {
  const host = await screen.findByTestId('cv-diff-editor')
  const content = await waitFor(() => {
    const el = host.querySelector('.cm-content')
    expect(el).not.toBeNull()
    return el as HTMLElement
  })
  return EditorView.findFromDOM(content)!
}

function replaceText(view: EditorView, text: string) {
  view.dispatch({ changes: { from: 0, to: view.state.doc.length, insert: text } })
}

const approveButton = () => screen.getByRole('button', { name: 'Подтвердить и собрать PDF' })

describe('CvReviewPanel', () => {
  it('shows the proposed CV with diff stats against the base CV', async () => {
    serve()
    renderWithClient(<CvReviewPanel job={job} />)

    const view = await editor()
    expect(view.state.doc.toString()).toBe(proposedCv)
    expect(screen.getByLabelText('Добавлено строк: 1, удалено строк: 1')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Сбросить правки' })).toBeDisabled()
  })

  it('approves the edited CV', async () => {
    const fetchMock = serve()
    renderWithClient(<CvReviewPanel job={job} />)

    const edited = proposedCv.replace('Senior .NET Engineer', 'Lead .NET Engineer')
    replaceText(await editor(), edited)
    expect(await screen.findByText('Есть ручные правки')).toBeInTheDocument()
    await userEvent.click(approveButton())

    await waitFor(() => expect(callsTo(fetchMock, 'POST', '/api/jobs/job1/approve')).toHaveLength(1))
    const [, init] = callsTo(fetchMock, 'POST', '/api/jobs/job1/approve')[0]
    expect(JSON.parse(init!.body as string)).toEqual({ cv: JSON.parse(edited) })
  })

  it('blocks approval of invalid JSON and resets edits', async () => {
    serve()
    renderWithClient(<CvReviewPanel job={job} />)

    replaceText(await editor(), '{ "basics": ')
    expect(await screen.findByRole('alert')).toHaveTextContent('Некорректный JSON')
    expect(approveButton()).toBeDisabled()
    expect(sessionStorage.getItem('cvacc.reviewDraft.job1')).toBe('{ "basics": ')

    await userEvent.click(screen.getByRole('button', { name: 'Сбросить правки' }))
    expect((await editor()).state.doc.toString()).toBe(proposedCv)
    expect(approveButton()).toBeEnabled()
    expect(sessionStorage.getItem('cvacc.reviewDraft.job1')).toBeNull()
  })

  it('restores an unsent draft and keeps it when switching to side by side', async () => {
    sessionStorage.setItem('cvacc.reviewDraft.job1', proposedCv.replace('Senior', 'Staff'))
    serve()
    renderWithClient(<CvReviewPanel job={job} />)

    expect((await editor()).state.doc.toString()).toContain('Staff')
    await userEvent.click(screen.getByRole('button', { name: 'Рядом' }))

    await waitFor(() => expect(screen.getByTestId('cv-diff-editor').querySelectorAll('.cm-editor')).toHaveLength(2))
    const sides = screen.getByTestId('cv-diff-editor').querySelectorAll('.cm-content')
    expect(EditorView.findFromDOM(sides[0] as HTMLElement)!.state.doc.toString()).toBe(baseCv)
    expect(EditorView.findFromDOM(sides[1] as HTMLElement)!.state.doc.toString()).toContain('Staff')
    expect(localStorage.getItem('cvacc.reviewMode')).toBe('split')
  })
})
