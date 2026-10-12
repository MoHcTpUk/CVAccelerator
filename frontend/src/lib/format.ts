/** Elapsed time between two ISO timestamps (`to` defaults to now), e.g. «0,7 с», «1 мин 58 с». */
export function formatDuration(from: string | null, to: string | null, now: number = Date.now()): string | null {
  if (!from) return null
  const ms = (to ? Date.parse(to) : now) - Date.parse(from)
  if (!Number.isFinite(ms)) return null
  const seconds = Math.max(0, ms) / 1000
  if (seconds < 10) return `${seconds.toFixed(1).replace('.', ',')} с`
  if (seconds < 60) return `${Math.floor(seconds)} с`
  const minutes = Math.floor(seconds / 60)
  return `${minutes} мин ${Math.floor(seconds - minutes * 60)} с`
}
