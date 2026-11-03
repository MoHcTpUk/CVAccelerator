/** Achievements at one job: the job (employer, position) and free text notes. */
export interface JobAchievements {
  job: string
  text: string
}

/**
 * The saved text is a JSON array of `{ job, text }`; the server turns it into one text for the agent. A text saved
 * before the jobs were split (free text) becomes one entry without a job. Always at least one entry.
 */
export function parseAchievements(saved: string): JobAchievements[] {
  if (saved.trim() === '') return [{ job: '', text: '' }]
  try {
    const parsed: unknown = JSON.parse(saved)
    if (Array.isArray(parsed)) {
      const entries = parsed
        .filter((e): e is Record<string, unknown> => typeof e === 'object' && e !== null)
        .map(e => ({ job: typeof e.job === 'string' ? e.job : '', text: typeof e.text === 'string' ? e.text : '' }))
      if (entries.length > 0) return entries
      return [{ job: '', text: '' }]
    }
  } catch {
    // Free text: see below.
  }
  return [{ job: '', text: saved }]
}

export function serializeAchievements(entries: JobAchievements[]): string {
  return JSON.stringify(entries)
}

/** Entries with any achievements: an empty one is not sent to the agent. */
export const filledAchievements = (entries: JobAchievements[]) => entries.filter(e => e.text.trim() !== '')

export const achievementsTabLabel = (entry: JobAchievements, index: number) =>
  entry.job.trim() || `Работа ${index + 1}`
