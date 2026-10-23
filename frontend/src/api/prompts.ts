import { getJson, postJson, putJson } from './client'
import type { PromptDto } from './types'

export function listPrompts(signal?: AbortSignal): Promise<PromptDto[]> {
  return getJson<PromptDto[]>('/api/prompts', signal)
}

/** Saves the user's text; jobs started afterwards use it. The default text is the same as a reset. */
export function savePrompt(id: string, text: string): Promise<PromptDto> {
  return putJson<PromptDto>(`/api/prompts/${encodeURIComponent(id)}`, { text })
}

/** Goes back to the built-in text. */
export function resetPrompt(id: string): Promise<PromptDto> {
  return postJson<PromptDto>(`/api/prompts/${encodeURIComponent(id)}/reset`, {})
}
