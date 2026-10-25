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

/** Who adapted the CV, e.g. «orca · claude-code · claude-sonnet-5-5» or «openrouter · openai/gpt-5.5». */
export function formatLlm(choice: { providerId: string; agentId: string | null; modelId: string }): string {
  return [choice.providerId, choice.agentId, choice.modelId].filter(Boolean).join(' · ')
}

const priceFormat = new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 3 })

/** «$3 / $15 за 1M токенов · контекст 1M»; unknown parts are left out. */
export function formatModelInfo(model: {
  promptPrice: number | null
  completionPrice: number | null
  contextLength: number | null
}): string {
  const parts: string[] = []
  if (model.promptPrice !== null && model.completionPrice !== null) {
    parts.push(
      model.promptPrice === 0 && model.completionPrice === 0
        ? 'бесплатно'
        : `$${priceFormat.format(model.promptPrice)} / $${priceFormat.format(model.completionPrice)} за 1M токенов`,
    )
  }
  if (model.contextLength) parts.push(`контекст ${formatTokens(model.contextLength)}`)
  return parts.join(' · ')
}

function formatTokens(tokens: number): string {
  if (tokens >= 1_000_000) return `${priceFormat.format(tokens / 1_000_000)}M`
  if (tokens >= 1000) return `${Math.round(tokens / 1000)}K`
  return String(tokens)
}
