import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { ApplicationDto } from '../api/types'
import { callsTo, jsonResponse, makeApplication as application, mockFetch, renderWithClient } from '../test/utils'
import { applicationStats, filterApplications, sortApplications } from '../lib/applications'
import { ApplicationsHistory } from './ApplicationsHistory'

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

describe('sortApplications', () => {
  it('puts favorites first and keeps the order otherwise', () => {
    const list = [items[0], { ...items[1], isFavorite: true }, items[2]]
    expect(sortApplications(list).map(a => a.id)).toEqual([2, 3, 1])
  })
})

describe('applicationStats', () => {
  it('splits applications into waiting, rejected and in progress, a rejection winning over an answer', () => {
    const list = [
      items[0],
      { ...items[1], isAnswered: true },
      { ...items[2], isAnswered: true, isRejected: true },
      application(4, 'Fabrikam', null, { isRejected: true }),
    ]
    expect(applicationStats(list)).toEqual({ total: 4, waiting: 1, rejected: 2, inProgress: 1 })
  })
})

describe('ApplicationsHistory', () => {
  it('shows the outcome counters over all applications', async () => {
    const list = [items[0], { ...items[1], isAnswered: true }, { ...items[2], isRejected: true }]
    mockFetch((method, url) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<ApplicationsHistory />)

    const stats = await screen.findByLabelText('Статистика подач')
    const value = (label: string) => within(stats).getByText(label).nextElementSibling?.textContent
    expect(value('Подано')).toBe('3')
    expect(value('Не ответили')).toBe('1')
    expect(value('Отказали')).toBe('1')
    expect(value('В работе')).toBe('1')
  })

  it('filters by an outcome counter, together with the search', async () => {
    const list = [
      items[0],
      { ...items[1], isAnswered: true },
      { ...items[2], isRejected: true },
      application(4, 'Contoso Labs', null, { isAnswered: true }),
    ]
    mockFetch((method, url) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<ApplicationsHistory />)
    const stats = await screen.findByLabelText('Статистика подач')
    const tile = (label: string) => within(stats).getByText(label).closest('button')!

    await userEvent.click(tile('В работе'))
    expect(tile('В работе')).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getAllByRole('row')).toHaveLength(3)
    expect(screen.getByText('Найдено: 2 из 4')).toBeInTheDocument()

    await userEvent.type(screen.getByLabelText('Поиск по компании'), 'labs')
    expect(screen.getAllByRole('row')).toHaveLength(2)
    await userEvent.clear(screen.getByLabelText('Поиск по компании'))

    await userEvent.click(tile('Отказали'))
    expect(screen.getAllByRole('row')).toHaveLength(2)

    await userEvent.click(tile('Отказали'))
    expect(screen.getAllByRole('row')).toHaveLength(5)
    expect(tile('Подано')).toHaveAttribute('aria-pressed', 'true')

    await userEvent.click(tile('Не ответили'))
    await userEvent.click(tile('Подано'))
    expect(screen.getByText('Всего: 4')).toBeInTheDocument()
  })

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

  it('scrolls to the highlighted application and lights it up once', async () => {
    mockFetch(() => jsonResponse(items))
    const scroll = vi.spyOn(Element.prototype, 'scrollIntoView')
    renderWithClient(<ApplicationsHistory highlightId={2} />)

    const row = (await screen.findByText('Contoso')).closest('tr')!
    expect(row).toHaveClass('history-highlight')
    expect(screen.getByText('Яндекс').closest('tr')).not.toHaveClass('history-highlight')
    expect(scroll).toHaveBeenCalledOnce()
    expect(scroll.mock.contexts[0]).toBe(row)

    fireEvent.animationEnd(within(row).getAllByRole('cell')[1], { animationName: 'history-highlight' })
    expect(row).not.toHaveClass('history-highlight')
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

  it('pins a favorite to the top', async () => {
    let list = items
    const fetchMock = mockFetch((method, url, init) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
      if (method === 'PATCH' && url === '/api/applications/1') {
        expect(JSON.parse(String(init?.body))).toEqual({ isFavorite: true })
        list = [{ ...items[2], isFavorite: true }, items[0], items[1]]
        return jsonResponse(list[0])
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<ApplicationsHistory />)

    await screen.findByText('Contoso')
    const last = screen.getAllByRole('row')[3]
    await userEvent.click(within(last).getByRole('button', { name: 'В избранное' }))

    await waitFor(() =>
      expect(within(screen.getAllByRole('row')[1]).getByRole('button', { name: 'Убрать из избранного' })).toBeInTheDocument(),
    )
    expect(callsTo(fetchMock, 'PATCH', '/api/applications/1')).toHaveLength(1)
  })

  it('saves a comment and shows it under the company', async () => {
    let list = items
    mockFetch((method, url, init) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
      if (method === 'PATCH' && url === '/api/applications/2') {
        expect(JSON.parse(String(init?.body))).toEqual({ comment: 'Ждём ответа' })
        list = items.map(a => (a.id === 2 ? { ...a, comment: 'Ждём ответа' } : a))
        return jsonResponse(list[1])
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<ApplicationsHistory />)

    const contoso = (await screen.findByText('Contoso')).closest('tr')!
    await userEvent.click(within(contoso).getByRole('button', { name: 'Комментарий' }))
    await userEvent.type(screen.getByRole('textbox', { name: 'Комментарий' }), 'Ждём ответа')
    await userEvent.click(screen.getByRole('button', { name: 'Сохранить' }))

    expect(await within(screen.getByText('Contoso').closest('tr')!).findByText('Ждём ответа')).toBeInTheDocument()
    expect(screen.queryByRole('textbox', { name: 'Комментарий' })).not.toBeInTheDocument()
  })

  it('marks a row with a color and clears it', async () => {
    let list = items.map(a => (a.id === 3 ? { ...a, color: 'blue' as const } : a))
    const bodies: unknown[] = []
    mockFetch((method, url, init) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
      if (method === 'PATCH' && url === '/api/applications/2') {
        const body = JSON.parse(String(init?.body)) as { color: string }
        bodies.push(body)
        list = list.map(a => (a.id === 2 ? { ...a, color: (body.color || null) as ApplicationDto['color'] } : a))
        return jsonResponse(list[1])
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<ApplicationsHistory />)

    expect((await screen.findByText('Яндекс')).closest('tr')).toHaveClass('history-color-blue')
    const contoso = () => screen.getByText('Contoso').closest('tr')!
    await userEvent.click(within(contoso()).getByRole('button', { name: 'Цвет' }))
    await userEvent.click(within(contoso()).getByRole('button', { name: 'Зелёный' }))
    await waitFor(() => expect(contoso()).toHaveClass('history-color-green'))

    await userEvent.click(within(contoso()).getByRole('button', { name: 'Цвет' }))
    await userEvent.click(within(contoso()).getByRole('button', { name: 'Без цвета' }))
    await waitFor(() => expect(contoso()).not.toHaveClass('history-color-green'))
    expect(bodies).toEqual([{ color: 'green' }, { color: '' }])
  })

  it('marks a vacancy as rejected and takes the mark back', async () => {
    let list = items
    const bodies: unknown[] = []
    mockFetch((method, url, init) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
      if (method === 'PATCH' && url === '/api/applications/2') {
        const body = JSON.parse(String(init?.body)) as { isRejected: boolean }
        bodies.push(body)
        list = list.map(a => (a.id === 2 ? { ...a, isRejected: body.isRejected } : a))
        return jsonResponse(list[1])
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<ApplicationsHistory />)

    const contoso = () => screen.getByText('Contoso').closest('tr')!
    await screen.findByText('Contoso')
    await userEvent.click(within(contoso()).getByRole('button', { name: 'Отказано' }))
    await waitFor(() => expect(contoso()).toHaveClass('history-rejected'))
    expect(within(contoso()).getByText('Отказано')).toHaveClass('history-rejected-badge')

    await userEvent.click(within(contoso()).getByRole('button', { name: 'Снять отказ' }))
    await waitFor(() => expect(contoso()).not.toHaveClass('history-rejected'))
    expect(bodies).toEqual([{ isRejected: true }, { isRejected: false }])
  })

  it('marks a vacancy as answered and takes the mark back', async () => {
    let list = items
    const bodies: unknown[] = []
    mockFetch((method, url, init) => {
      if (method === 'GET' && url === '/api/applications') return jsonResponse(list)
      if (method === 'PATCH' && url === '/api/applications/2') {
        const body = JSON.parse(String(init?.body)) as { isAnswered: boolean }
        bodies.push(body)
        list = list.map(a => (a.id === 2 ? { ...a, isAnswered: body.isAnswered } : a))
        return jsonResponse(list[1])
      }
      throw new Error(`Unexpected request ${method} ${url}`)
    })
    renderWithClient(<ApplicationsHistory />)

    const contoso = () => screen.getByText('Contoso').closest('tr')!
    await screen.findByText('Contoso')
    await userEvent.click(within(contoso()).getByRole('button', { name: 'Ответили' }))
    await waitFor(() => expect(contoso()).toHaveClass('history-answered'))
    expect(within(contoso()).getByText('Ответили')).toHaveClass('history-answered-badge')

    await userEvent.click(within(contoso()).getByRole('button', { name: 'Снять ответ' }))
    await waitFor(() => expect(contoso()).not.toHaveClass('history-answered'))
    expect(bodies).toEqual([{ isAnswered: true }, { isAnswered: false }])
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
