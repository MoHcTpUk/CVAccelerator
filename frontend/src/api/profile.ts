import { getJson, putJson } from './client'
import type { ProfileDto } from './types'

export function getProfile(signal?: AbortSignal): Promise<ProfileDto> {
  return getJson<ProfileDto>('/api/profile', signal)
}

/** Only a CV the server parses is saved (400 otherwise); returns the whole profile. */
export function saveBaseCv(text: string): Promise<ProfileDto> {
  return putJson<ProfileDto>('/api/profile/base-cv', { text })
}

/** Any text, an empty one too; returns the whole profile. */
export function saveAchievements(text: string): Promise<ProfileDto> {
  return putJson<ProfileDto>('/api/profile/achievements', { text })
}
