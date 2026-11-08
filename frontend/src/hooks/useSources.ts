import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { createSource, deleteSource, listSources, reorderSources, updateSource } from '../api/sources'
import type { SaveSourceRequest, SourceDto } from '../api/types'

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

/** Shows the new order at once and goes back to the previous one if the server refuses it. */
export function useReorderSources() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (ids: number[]) => reorderSources(ids),
    onMutate: async ids => {
      await client.cancelQueries({ queryKey: SOURCES_KEY })
      const previous = client.getQueryData<SourceDto[]>(SOURCES_KEY)
      if (previous) {
        const byId = new Map(previous.map(source => [source.id, source]))
        client.setQueryData(SOURCES_KEY, ids.flatMap(id => byId.get(id) ?? []))
      }
      return { previous }
    },
    onError: (_error, _ids, context) => client.setQueryData(SOURCES_KEY, context?.previous),
    onSettled: () => client.invalidateQueries({ queryKey: SOURCES_KEY }),
  })
}

export function useDeleteSource() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => deleteSource(id),
    onSuccess: () => client.invalidateQueries({ queryKey: SOURCES_KEY }),
  })
}
