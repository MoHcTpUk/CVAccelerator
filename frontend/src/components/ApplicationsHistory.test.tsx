import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { ApplicationDto } from '../api/types'
import { callsTo, jsonResponse, mockFetch, renderWithClient } from '../test/utils'
import { filterApplications } from '../lib/applications'
import { ApplicationsHistory } from './ApplicationsHistory'

function application(id: number, companyName: string | null, vacancyUrl: string | null = null): ApplicationDto {
  return {
    id,
    jobId: `job${id}`,
    companyName,
    vacancyUrl,
    agentId: 'claude-code',
    modelId: 'claude-sonnet-5-5',
    adaptedAt: '2026-10-12T10:00:00Z',
    submittedAt: '2026-10-12T10:05:00Z',
    pdfFileName: `cv-${id}.pdf`,
    pdfUrl: `/api/applications/${id}/pdf`,
    cvUrl: `/api/applications/${id}/cv`,
    vacancyText: null,
  }
}

const items = [
  application(3, 'Яндекс', 'https://yandex.example/jobs/1'),
  application(2, 'Contoso'),
  application(1, null),
]

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('filterApplications', () => {
  it('matches the company case-insensitively, also in Cyrillic', () => {
    expect(filterApplications(items, 'яндекс').map(a => a.id)).toEqual([3])
    expect(filterApplications(items, ' CONTO ').map(a => a.id)).toEqual([2])
    expect(filterApplications(items, '').map(a => a.id)).toEqual([3, 2, 1])
  })
})

describe('ApplicationsHistory', () => {
  it('lists applications, filters them and shows the vacancy text', async () => {
    mockFetch((method, url) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(items)
      if (method === 'GET' && url === '/api/applications/3') return jsonResponse({ ...items[0], vacancyText: 'Senior .NET' })
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<ApplicationsHistory />)

    const rows = await screen.findAllByRole('row')
    expect(rows).toHaveLength(4)
    expect(screen.getByText('Всего: 3')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'https://yandex.example/jobs/1' })).toHaveAttribute('target', '_blank')

    await userEvent.type(screen.getByLabelText('Поиск по компании'), 'conto')
    expect(screen.getAllByRole('row')).toHaveLength(2)
    expect(screen.getByText('Найдено: 1 из 3')).toBeInTheDocument()

    await userEvent.clear(screen.getByLabelText('Поиск по компании'))
    const yandex = screen.getByText('Яндекс').closest('tr')!
    await userEvent.click(within(yandex).getByRole('button', { name: 'Вакансия' }))
    expect(await screen.findByText('Senior .NET')).toBeInTheDocument()
  })

  it('deletes an application after confirmation', async () => {
    let list = items
    const fetchMock = mockFetch((method, url) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
      if (method === 'DELETE' && url === '/api/applications/2') {
        list = items.filter(a => a.id !== 2)
        return new Response(null, { status: 204 })
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    renderWithClient(<ApplicationsHistory />)

    const contoso = (await screen.findByText('Contoso')).closest('tr')!
    await userEvent.click(within(contoso).getByRole('button', { name: 'Удалить' }))

    await waitFor(() => expect(screen.queryByText('Contoso')).not.toBeInTheDocument())
    expect(callsTo(fetchMock, 'DELETE', '/api/applications/2')).toHaveLength(1)
  })

  it('links the CSV export to the backend endpoint', async () => {
    mockFetch(() => jsonResponse(items))
    renderWithClient(<ApplicationsHistory />)

    const link = await screen.findByRole('link', { name: 'Экспорт в CSV' })
    expect(link).toHaveAttribute('href', '/api/applications/export')
    expect(link).toHaveAttribute('download')
  })

  it('shows a hint when the history is empty', async () => {
    mockFetch(() => jsonResponse([]))
    renderWithClient(<ApplicationsHistory />)

    expect(await screen.findByText(/Подач пока нет/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Экспорт в CSV' })).toBeDisabled()
  })
})
