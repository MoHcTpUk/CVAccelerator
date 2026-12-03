import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { getCvLength } from '../api/cv'
import { validateCv } from '../lib/cvValidation'
import { useDebounced } from './useDebounced'

const DEBOUNCE_MS = 400

/**
 * Length of the CV being edited on review, in visible characters. Counted by the server (one count for the limit and
 * the UI) ~400 ms after the last edit; `initialLength` stands for the unedited `initialText`. While the JSON is invalid,
 * or a count is on its way, the last known length is kept.
 */
export function useCvLength(text: string, initialText: string, initialLength: number | null, enabled: boolean) {
  const debounced = useDebounced(text, DEBOUNCE_MS)
  const edited = debounced !== initialText
  const validation = validateCv(debounced)
  const query = useQuery({
    queryKey: ['cv-length', debounced],
    queryFn: ({ signal }) => getCvLength(validation.status === 'valid' ? validation.cv : null, signal),
    enabled: enabled && edited && validation.status === 'valid',
    staleTime: Infinity,
    gcTime: 60_000,
  })

  const current = !edited ? initialLength : query.data?.length
  const [last, setLast] = useState(initialLength)
  // Remembered during render (no effect): the value to show while the next one is unknown.
  if (current != null && current !== last) setLast(current)
  return current ?? last
}
