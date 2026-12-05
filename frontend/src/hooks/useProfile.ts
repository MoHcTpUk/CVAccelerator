import { type QueryClient, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'
import { getProfile, saveBaseCv } from '../api/profile'
import type { ProfileDto } from '../api/types'
import { validateCv } from '../lib/cvValidation'
import { readStorage, writeStorage } from './useLocalStorage'

const PROFILE_KEY = ['profile']

// Where the UI kept the base CV before the server stored it.
const LEGACY_BASE_CV_KEY = 'cvacc.baseCv'

/** The base CV saved on the server. */
export function useProfile() {
  return useQuery({ queryKey: PROFILE_KEY, queryFn: ({ signal }) => loadProfile(signal) })
}

export function useSaveBaseCv() {
  const client = useQueryClient()
  return useMutation({ mutationFn: saveBaseCv, onSuccess: profile => setProfile(client, profile) })
}

/** The server answers with the profile as saved, so it is updated without a refetch. */
function setProfile(client: QueryClient, profile: ProfileDto) {
  client.setQueryData<ProfileDto>(PROFILE_KEY, profile)
}

async function loadProfile(signal: AbortSignal): Promise<ProfileDto> {
  return moveLocalStorage(await getProfile(signal))
}

/**
 * Moves the base CV kept in `localStorage` to the server once, then forgets it. It goes only to a server that has none.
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
  return profile
}
