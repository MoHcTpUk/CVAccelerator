import { getJson } from './client'
import type { DefaultAchievementsDto } from './types'

/** The text of `Achievements:DefaultFile`, read by the server on every request. */
export function getDefaultAchievements(signal?: AbortSignal): Promise<DefaultAchievementsDto> {
  return getJson<DefaultAchievementsDto>('/api/achievements/default', signal)
}
