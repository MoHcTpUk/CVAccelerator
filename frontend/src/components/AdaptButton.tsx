import { canAdapt, type AdaptConditions } from '../lib/adaptConditions'

interface Props extends AdaptConditions {
  onClick: () => void
}

export function AdaptButton({ onClick, ...conditions }: Props) {
  const busy = conditions.submitting || conditions.jobStatus === 'Queued' || conditions.jobStatus === 'Running'
  return (
    <button type="button" className="button primary" disabled={!canAdapt(conditions)} onClick={onClick}>
      {busy ? 'Адаптировать…' : 'Адаптировать'}
    </button>
  )
}
