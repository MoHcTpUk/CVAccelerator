import { useEffect, useRef } from 'react'
import type { JobDto } from '../api/types'
import { playNotification } from '../lib/sounds'

/** Plays the notification when the shown job reaches AwaitingSkills, AwaitingReview or Succeeded; a job seen for the first time (e.g. after a reload) stays quiet. */
export function useCompletionSound(job: JobDto | undefined) {
  const previous = useRef<{ id: string; status: JobDto['status'] } | null>(null)
  const id = job?.id
  const status = job?.status

  useEffect(() => {
    const before = previous.current
    previous.current = id !== undefined && status !== undefined ? { id, status } : null
    if (!before || id === undefined || before.id !== id || before.status === status) return
    if (status === 'AwaitingSkills' || status === 'AwaitingReview' || status === 'Succeeded') playNotification()
  }, [id, status])
}
