import { type QueryClient, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { getProfile, saveAchievements, saveBaseCv } from '../api/profile'
import type { ProfileDto } from '../api/types'
import { validateCv } from '../lib/cvValidation'
import { readStorage, writeStorage } from './useLocalStorage'

const PROFILE_KEY = ['profile']

// Where the UI kept the base CV and the user's achievements before the server stored them.
const LEGACY_BASE_CV_KEY = 'cvacc.baseCv'
const LEGACY_ACHIEVEMENTS_KEY = 'cvacc.achievements'

/** The base CV and the achievements saved on the server. */
export function useProfile() {
  return useQuery({ queryKey: PROFILE_KEY, queryFn: ({ signal }) => loadProfile(signal) })
}

export function useSaveBaseCv() {
  const client = useQueryClient()
  return useMutation({ mutationFn: saveBaseCv, onSuccess: profile => setProfile(client, profile) })
}

export function useSaveAchievements() {
  const client = useQueryClient()
  return useMutation({ mutationFn: saveAchievements, onSuccess: profile => setProfile(client, profile) })
}

/** The server answers with the profile as saved, so it is updated without a refetch. */
function setProfile(client: QueryClient, profile: ProfileDto) {
  client.setQueryData<ProfileDto>(PROFILE_KEY, profile)
}

async function loadProfile(signal: AbortSignal): Promise<ProfileDto> {
  return moveLocalStorage(await getProfile(signal))
}

/**
 * Moves the texts kept in `localStorage` to the server once, then forgets them. The base CV goes only to a server
 * that has none; the achievements always do: the stored text is what the field showed instead of the server's default.
 */
async function moveLocalStorage(profile: ProfileDto): Promise<ProfileDto> {
  const baseCv = readStorage('localStorage', LEGACY_BASE_CV_KEY)
  if (baseCv !== null) {
    let moved = true
    if (profile.baseCv === null && validateCv(baseCv).status === 'valid') {
      try {
        profile = await saveBaseCv(baseCv)
      } catch (error) {
        // A CV the server rejects (no job could use it either) is left in localStorage rather than lost.
        if (!(error instanceof ApiError && error.status === 400)) throw error
        moved = false
      }
    }
    if (moved) writeStorage('localStorage', LEGACY_BASE_CV_KEY, null)
  }

  const achievements = readStorage('localStorage', LEGACY_ACHIEVEMENTS_KEY)
  if (achievements !== null) {
    profile = await saveAchievements(achievements)
    writeStorage('localStorage', LEGACY_ACHIEVEMENTS_KEY, null)
  }
  return profile
}
