import { type QueryClient, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { listPrompts, resetPrompt, savePrompt } from '../api/prompts'
import type { PromptDto } from '../api/types'

const PROMPTS_KEY = ['prompts']

export function usePrompts() {
  return useQuery({ queryKey: PROMPTS_KEY, queryFn: ({ signal }) => listPrompts(signal) })
}

export function useSavePrompt() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, text }: { id: string; text: string }) => savePrompt(id, text),
    onSuccess: prompt => replacePrompt(client, prompt),
  })
}

export function useResetPrompt() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => resetPrompt(id),
    onSuccess: prompt => replacePrompt(client, prompt),
  })
}

/** The server answers with the prompt as saved, so the list is updated without a refetch. */
function replacePrompt(client: QueryClient, prompt: PromptDto) {
  client.setQueryData<PromptDto[]>(PROMPTS_KEY, list => list?.map(p => (p.id === prompt.id ? prompt : p)))
}
