import type { ProblemDetails } from './types'

export const SERVER_UNAVAILABLE = 'Сервер недоступен'

/** Any failed API call: non-2xx response (status + ProblemDetails) or network error (status 0). */
export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails | null

  constructor(status: number, problem: ProblemDetails | null, message?: string) {
    super(message ?? problem?.detail ?? problem?.title ?? `Ошибка HTTP ${status}`)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }
}

/**
 * Sends a request and returns the response if its status is 2xx or listed in `acceptStatuses`.
 * Aborts (from TanStack Query cancellation) are rethrown as is.
 */
export async function send(path: string, init?: RequestInit, acceptStatuses: number[] = []): Promise<Response> {
  let response: Response
  try {
    response = await fetch(path, init)
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error
    throw new ApiError(0, null, SERVER_UNAVAILABLE)
  }
  if (response.ok || acceptStatuses.includes(response.status)) return response
  throw new ApiError(response.status, await readProblem(response))
}

async function readProblem(response: Response): Promise<ProblemDetails | null> {
  const contentType = response.headers.get('content-type') ?? ''
  if (!contentType.includes('json')) return null
  try {
    return (await response.json()) as ProblemDetails
  } catch {
    return null
  }
}

export async function getJson<T>(path: string, signal?: AbortSignal): Promise<T> {
  const response = await send(path, { headers: { Accept: 'application/json' }, signal })
  return (await response.json()) as T
}

export async function postJson<T>(path: string, body: unknown): Promise<T> {
  const response = await send(path, {
    method: 'POST',
    headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  return (await response.json()) as T
}

export async function getBlob(path: string, signal?: AbortSignal): Promise<Blob> {
  const response = await send(path, { signal })
  return response.blob()
}
