import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { createSource, deleteSource, listSources, updateSource } from '../api/sources'
import type { SaveSourceRequest } from '../api/types'

const SOURCES_KEY = ['sources']

export function useSources() {
  return useQuery({ queryKey: SOURCES_KEY, queryFn: ({ signal }) => listSources(signal) })
}

export function useCreateSource() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (request: SaveSourceRequest) => createSource(request),
    onSuccess: () => client.invalidateQueries({ queryKey: SOURCES_KEY }),
  })
}

export function useUpdateSource() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, request }: { id: number; request: SaveSourceRequest }) => updateSource(id, request),
    onSuccess: () => client.invalidateQueries({ queryKey: SOURCES_KEY }),
  })
}

export function useDeleteSource() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => deleteSource(id),
    onSuccess: () => client.invalidateQueries({ queryKey: SOURCES_KEY }),
  })
}
