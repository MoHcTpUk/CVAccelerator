import { useQuery } from '@tanstack/react-query'
import { getDefaultAchievements } from '../api/achievements'

export function useDefaultAchievements() {
  return useQuery({ queryKey: ['achievements', 'default'], queryFn: ({ signal }) => getDefaultAchievements(signal) })
}
