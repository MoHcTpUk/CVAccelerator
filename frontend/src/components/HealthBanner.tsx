import { useQuery } from '@tanstack/react-query'
import { getHealth } from '../api/health'

const HEALTH_INTERVAL_MS = 30_000

/** Polls `/health`; shows what is Unhealthy (e.g. «Orca не запущена») or that the server is down. */
export function HealthBanner() {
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
