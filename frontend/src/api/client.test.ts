import { describe, expect, it, vi } from 'vitest'
import { jsonResponse, mockFetch, problemResponse } from '../test/utils'
import { ApiError, getJson, SERVER_UNAVAILABLE } from './client'

describe('api client', () => {
  it('turns problem+json into ApiError with ProblemDetails', async () => {
    mockFetch(() => problemResponse(404, 'Not Found', 'Задача не найдена'))

    const error = (await getJson('/api/jobs/x').catch(e => e)) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(404)
    expect(error.problem).toMatchObject({ title: 'Not Found', detail: 'Задача не найдена' })
    expect(error.message).toBe('Задача не найдена')
  })

  it('reports a network failure as «Сервер недоступен»', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.reject(new TypeError('Failed to fetch'))))

    const error = (await getJson('/api/agents').catch(e => e)) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(0)
    expect(error.message).toBe(SERVER_UNAVAILABLE)
  })

  it('returns parsed JSON on success', async () => {
    mockFetch(() => jsonResponse([{ id: 'claude' }]))
    await expect(getJson('/api/agents')).resolves.toEqual([{ id: 'claude' }])
  })
})
