import { useEffect, useState } from 'react'
import { type ApiError, asApiError } from '../api/client'

const SAVE_DELAY_MS = 800

/** `null` — not edited; `unsaved` — waits for a pause in typing or cannot be saved (see `canSave`). */
export type AutosaveStatus = null | 'unsaved' | 'saving' | 'saved' | 'error'

export interface AutosavedText {
  value: string
  /** The saved text is loaded, so the field may be edited. */
  ready: boolean
  status: AutosaveStatus
  error: ApiError | null
  edit: (text: string) => void
  /** Drops the edit: the field shows the saved text again. */
  discard: () => void
}

/** The part of a `useMutation` result the hook needs. */
interface Save {
  mutate: (text: string) => void
  isPending: boolean
  error: unknown
  variables: string | undefined
}

/**
 * A text kept on the server and edited in a field: until edited it follows `saved` (undefined — not loaded yet); an
 * edit is saved after a pause in typing unless `canSave` rejects it (e.g. invalid JSON).
 */
export function useAutosavedText(
  saved: string | undefined,
  save: Save,
  canSave: (text: string) => boolean = () => true,
): AutosavedText {
  const [draft, setDraft] = useState<string | null>(null)
  const { mutate } = save
  const toSave = draft !== null && saved !== undefined && draft !== saved && canSave(draft) ? draft : null

  useEffect(() => {
    if (toSave === null) return
    const timer = setTimeout(() => mutate(toSave), SAVE_DELAY_MS)
    return () => clearTimeout(timer)
  }, [toSave, mutate])

  const failed = save.error && save.variables === draft
  const status: AutosaveStatus =
    draft === null ? null : save.isPending ? 'saving' : failed ? 'error' : draft === saved ? 'saved' : 'unsaved'

  return {
    value: draft ?? saved ?? '',
    ready: saved !== undefined,
    status,
    error: failed ? asApiError(save.error) : null,
    edit: setDraft,
    discard: () => setDraft(null),
  }
}
