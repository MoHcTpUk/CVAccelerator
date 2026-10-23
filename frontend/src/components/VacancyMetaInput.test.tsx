import { useState } from 'react'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { ApplicationDto } from '../api/types'
import { formatDate, sentBefore } from '../lib/applications'
import { callsTo, jsonResponse, makeApplication, mockFetch, renderWithClient } from '../test/utils'
import { VacancyMetaInput } from './VacancyMetaInput'

const items = [
  makeApplication(3, 'Contoso'),
  makeApplication(2, 'Яндекс', null, { submittedAt: '2026-10-01T09:00:00Z' }),
  makeApplication(1, 'Яндекс Маркет', null, { submittedAt: '2026-10-12T10:05:00Z' }),
  makeApplication(4, null),
]

function Form({ jobId = null, onOpen = () => {} }: { jobId?: string | null; onOpen?: (id: number) => void }) {
  const [companyName, setCompanyName] = useState('')
  return (
    <VacancyMetaInput
      companyName={companyName}
      vacancyUrl=""
      jobId={jobId}
      onCompanyNameChange={setCompanyName}
      onVacancyUrlChange={() => {}}
      onOpenApplication={onOpen}
    />
  )
}

function serveHistory(list: ApplicationDto[]) {
  return mockFetch((method, url) => {
    if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
    throw new Error(`Unexpected request ${method} ${url}`)
  })
}

describe('sentBefore', () => {
  it('finds a partial name case-insensitively, newest first', () => {
    expect(sentBefore(items, ' ЯНД ', null).map(a => a.id)).toEqual([1, 2])
    expect(sentBefore(items, 'маркет', null).map(a => a.id)).toEqual([1])
    expect(sentBefore(items, 'Northwind', null)).toEqual([])
  })

  it('also finds a company whose name is part of the typed one', () => {
    expect(sentBefore(items, 'ООО «Яндекс Маркет»', null).map(a => a.id)).toEqual([1, 2])
    expect(sentBefore(items, 'Яндекс Cloud', null).map(a => a.id)).toEqual([2])
  })

  it('ignores too short names and the current job', () => {
    expect(sentBefore(items, 'я', null)).toEqual([])
    expect(sentBefore(items, '  ', null)).toEqual([])
    expect(sentBefore([makeApplication(5, ' E ')], 'Hey Inc', null)).toEqual([])
    expect(sentBefore(items, 'яндекс', 'job1').map(a => a.id)).toEqual([2])
  })
})

describe('VacancyMetaInput', () => {
  it('loads the history once a name is typed and notes the companies already sent to', async () => {
    const fetchMock = serveHistory(items)
    renderWithClient(<Form />)

    await userEvent.type(screen.getByLabelText('Компания'), 'я')
    expect(callsTo(fetchMock, 'GET', '/api/applications')).toHaveLength(0)

    await userEvent.type(screen.getByLabelText('Компания'), 'нд')
    expect(await screen.findByRole('status')).toHaveTextContent(
      `Уже отправляли (2): «Яндекс Маркет» — ${formatDate('2026-10-12T10:05:00Z')}; «Яндекс» — ${formatDate('2026-10-01T09:00:00Z')}`,
    )
    expect(callsTo(fetchMock, 'GET', '/api/applications')).toHaveLength(1)

    // A longer name finds the company it contains.
    await userEvent.type(screen.getByLabelText('Компания'), 'екс Cloud')
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent(`Уже отправляли: «Яндекс» — ${formatDate('2026-10-01T09:00:00Z')}`),
    )

    await userEvent.clear(screen.getByLabelText('Компания'))
    await userEvent.type(screen.getByLabelText('Компания'), 'Northwind')
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('opens a matched application on click', async () => {
    serveHistory(items)
    const onOpen = vi.fn()
    renderWithClient(<Form onOpen={onOpen} />)

    await userEvent.type(screen.getByLabelText('Компания'), 'яндекс')
    await userEvent.click(await screen.findByRole('button', { name: /^«Яндекс» — / }))
    expect(onOpen).toHaveBeenCalledWith(2)
  })

  it('does not count the current job and only counts matches beyond the first three', async () => {
    serveHistory([1, 2, 3, 4, 5].map(id => makeApplication(id, `Contoso ${id}`)))
    renderWithClient(<Form jobId="job5" />)

    await userEvent.type(screen.getByLabelText('Компания'), 'contoso')
    const notice = await screen.findByRole('status')
    expect(notice).toHaveTextContent(/^Уже отправляли \(4\): «Contoso 1».*«Contoso 3» — [^;]+ и ещё 1$/)
    expect(notice).not.toHaveTextContent('Contoso 5')
  })
})
