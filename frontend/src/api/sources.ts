import { deleteResource, getJson, postJson, putJson } from './client'
import type { SaveSourceRequest, SourceDto } from './types'

export function listSources(signal?: AbortSignal): Promise<SourceDto[]> {
  return getJson<SourceDto[]>('/api/sources', signal)
}

export function createSource(request: SaveSourceRequest): Promise<SourceDto> {
  return postJson<SourceDto>('/api/sources', request)
}

export function updateSource(id: number, request: SaveSourceRequest): Promise<SourceDto> {
  return putJson<SourceDto>(`/api/sources/${id}`, request)
}

/** Arranges the sources in the order of `ids` (all of them); returns the list in the new order. */
export function reorderSources(ids: number[]): Promise<SourceDto[]> {
  return putJson<SourceDto[]>('/api/sources/order', { ids })
}

export function deleteSource(id: number): Promise<void> {
  return deleteResource(`/api/sources/${id}`)
}
