import { send } from './client'
import type { CvLengthResponse } from './types'

/** Visible characters of the CV, counted by the server as the one-page limit counts them. */
export async function getCvLength(cv: unknown, signal?: AbortSignal): Promise<CvLengthResponse> {
  const response = await send('/api/cv/length', {
    method: 'POST',
    headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
    body: JSON.stringify({ cv }),
    signal,
  })
  return (await response.json()) as CvLengthResponse
}
