import type { ReactElement } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { vi } from 'vitest'
import type { AgentDto, ApplicationDto, JobDto } from '../api/types'

export function renderWithClient(ui: ReactElement) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, refetchOnWindowFocus: false } } })
  return render(<QueryClientProvider client={client}>{ui}</QueryClientProvider>)
}

export function jsonResponse(body: unknown, status = 200, contentType = 'application/json; charset=utf-8'): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': contentType } })
}

export function problemResponse(status: number, title: string, detail: string): Response {
  return jsonResponse({ type: 'about:blank', title, status, detail, traceId: '00-test' }, status, 'application/problem+json')
}

export type FetchHandler = (method: string, url: string, init?: RequestInit) => Response | Promise<Response>

/** Replaces global `fetch` with a router; unknown requests fail the test loudly. */
export function mockFetch(handler: FetchHandler) {
  const fn = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url
    return handler(init?.method ?? 'GET', url, init)
  })
  vi.stubGlobal('fetch', fn)
  return fn
}

export function callsTo(fetchMock: ReturnType<typeof mockFetch>, method: string, url: string) {
  return fetchMock.mock.calls.filter(([input, init]) => input === url && (init?.method ?? 'GET') === method)
}

export const agents: AgentDto[] = [
  { id: 'claude', displayName: 'Claude Code', models: ['claude-haiku-4-5', 'claude-sonnet-5-5'] },
  { id: 'other', displayName: 'Other agent', models: ['other-small', 'other-large'] },
]

export const validCvText = JSON.stringify({ basics: { name: 'Test Person' }, work: [] }, null, 2)

export function makeJob(overrides: Partial<JobDto> = {}): JobDto {
  return {
    id: 'job1',
    status: 'Queued',
    agentId: 'claude',
    modelId: 'claude-haiku-4-5',
    companyName: null,
    vacancyUrl: null,
    createdAt: '2026-10-12T10:00:00Z',
    startedAt: null,
    finishedAt: null,
    currentStep: null,
    steps: [
      { name: 'adapt', status: 'Pending', startedAt: null, finishedAt: null, message: null, artifactUrl: null, artifactFileName: null, summary: null },
      { name: 'render-latex', status: 'Pending', startedAt: null, finishedAt: null, message: null, artifactUrl: null, artifactFileName: null, summary: null },
      { name: 'export-pdf', status: 'Pending', startedAt: null, finishedAt: null, message: null, artifactUrl: null, artifactFileName: null, summary: null },
    ],
    error: null,
    pdfUrl: null,
    fileName: null,
    reviewUrl: null,
    applicationId: null,
    ...overrides,
  }
}

export function makeApplication(
  id: number,
  companyName: string | null,
  vacancyUrl: string | null = null,
  extra: Partial<ApplicationDto> = {},
): ApplicationDto {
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
    comment: null,
    color: null,
    isFavorite: false,
    isRejected: false,
    isAnswered: false,
    ...extra,
  }
}
