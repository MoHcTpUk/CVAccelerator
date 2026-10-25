import { useQuery } from '@tanstack/react-query'
import { getHealth } from '../api/health'

const HEALTH_INTERVAL_MS = 30_000

interface Props {
  /** Ids of all providers: their health checks are named after them. */
  providerIds: string[]
  selectedProviderId: string | null
}

/**
 * Polls `/health`; shows what is Unhealthy (e.g. «Orca не запущена») or that the server is down. Checks of providers
 * other than the selected one are skipped: they do not affect the jobs started from the UI.
 */
export function HealthBanner({ providerIds, selectedProviderId }: Props) {
  const { data, error } = useQuery({
    queryKey: ['health'],
    queryFn: ({ signal }) => getHealth(signal),
    refetchInterval: HEALTH_INTERVAL_MS,
    retry: false,
  })

  const problems = error
    ? [error.message]
    : (data?.checks ?? [])
        .filter(c => c.status === 'Unhealthy')
        .filter(c => c.name === selectedProviderId || !providerIds.includes(c.name))
        .map(c => `${c.name}: ${c.description ?? 'недоступно'}`)
  if (problems.length === 0) return null

  return (
    <div className="health-banner" role="status">
      <strong>Сервис работает не полностью.</strong>
      <ul>
        {problems.map(p => (
          <li key={p}>{p}</li>
        ))}
      </ul>
    </div>
  )
}
